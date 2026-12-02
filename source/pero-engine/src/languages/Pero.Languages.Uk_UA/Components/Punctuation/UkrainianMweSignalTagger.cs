using System.Collections.Frozen;
using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Punctuation;

/// <summary>
/// Stage A single-pass O(N) lexical &amp; multi-word expression (MWE) signal tagger.
/// Packs morphological roles, closed-class conjunction/parenthetical subclasses, delimiter roles,
/// and prefix-trie MWE matches (with optional single-comma gap tolerance) into 64-bit
/// <see cref="PunctuationTokenFlags"/> arrays and immutable <see cref="MweMatch"/> lists.
/// </summary>
public sealed class UkrainianMweSignalTagger
{
    private const int MaxTrieDepth = 6;

    private static readonly string[] _participleSurfaceSuffixes =
    [
        "ний", "на", "не", "ні", "ного", "ної", "ному", "ній", "ним", "ною", "них", "ними",
        "тий", "та", "те", "ті", "того", "тої", "тому", "тій", "тим", "тою", "тих", "тими",
        "чий", "ча", "че", "чі", "чого", "чої", "чому", "чій", "чим", "чою", "чих", "чими"
    ];

    private static readonly string[] _participleLemmaSuffixes =
    [
        "ений", "єний", "аний", "яний", "оний",
        "итий", "утий", "ютий", "отий",
        "учий", "ючий", "ачий", "ячий"
    ];

    private static readonly FrozenSet<string> _fallbackCopulas =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "бути", "стати", "ставати", "здаватися", "вважатися",
            "виявлятися", "залишатися", "виглядати", "називатися"
        }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> _fallbackPersonalPronouns =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "я", "ти", "він", "вона", "воно", "ми", "ви", "вони"
        }.ToFrozenSet(StringComparer.Ordinal);

    private readonly PunctuationProfile _profile;
    private readonly MorphologyAgreementProfile? _agreementProfile;
    private readonly MweTrieNode _mweRoot;

    public UkrainianMweSignalTagger(
        PunctuationProfile profile,
        MorphologyAgreementProfile? agreementProfile = null)
    {
        ArgumentNullException.ThrowIfNull(profile);

        _profile = profile;
        _agreementProfile = agreementProfile;
        _mweRoot = BuildMweTrie(profile);
    }

    public IReadOnlyList<MweMatch> TagSentence(
        Sentence sentence,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        PunctuationTokenFlags[] flagsByToken,
        IArtifactClaimLayer? claimLayer = null)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(candidatesByToken);
        ArgumentNullException.ThrowIfNull(packedByToken);
        ArgumentNullException.ThrowIfNull(knownMask);
        ArgumentNullException.ThrowIfNull(flagsByToken);

        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count == 0)
            return [];

        bool isSentenceStart = true;

        // Pass A1: Single-token morphological, lexical, and raw delimiter flags
        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            int docIdx = tok.DocumentIndex;
            if ((uint)docIdx >= (uint)flagsByToken.Length)
                continue;

            PunctuationTokenFlags flags = PunctuationTokenFlags.None;
            if (claimLayer is not null && claimLayer.IsClaimed(tok.Span))
                flags |= PunctuationTokenFlags.HasSpellingOrArtifactClaim;

            if (tok.Kind == TokenKind.ProtectedEntity)
            {
                flagsByToken[docIdx] = flags | PunctuationTokenFlags.IsInsideProtectedEntity;
                isSentenceStart = false;
                continue;
            }

            if (tok.Kind is TokenKind.Punctuation or TokenKind.Symbol)
            {
                flags |= ClassifyPunctuationToken(tok);
                flagsByToken[docIdx] = flags;
                continue;
            }

            if (tok.Kind == TokenKind.Number)
            {
                flagsByToken[docIdx] = flags | PunctuationTokenFlags.IsNumeral;
                isSentenceStart = false;
                continue;
            }

            if (tok.Kind != TokenKind.Word)
            {
                flagsByToken[docIdx] = flags;
                continue;
            }

            bool isKnown = (uint)docIdx < (uint)knownMask.Length && knownMask[docIdx];
            if (!isKnown)
                flags |= PunctuationTokenFlags.IsOovToken;

            string norm = UkrainianWordNormalizer.NormalizeForLexicon(tok.NormalizedText);
            if (!isSentenceStart && tok.HasTrait(TokenTraits.StartsUpper))
                flags |= PunctuationTokenFlags.IsProperNounCandidate;

            if (isKnown)
            {
                PackedUkTag[] packed = (uint)docIdx < (uint)packedByToken.Length ? packedByToken[docIdx] ?? [] : [];
                IReadOnlyList<MorphologicalEntry> entries = (uint)docIdx < (uint)candidatesByToken.Length
                    ? candidatesByToken[docIdx] ?? []
                    : [];

                flags |= ClassifyMorphology(norm, packed, entries);
            }

            flags |= ClassifySingleWordLexicon(norm);

            // Handle unmerged hyphenated single-token lexicon entries (e.g., "як-от", "по-перше", "все-таки")
            if (TryReadUnmergedHyphenatedWord(tokens, i, out string hyphenNorm, out int hyphenEndLocal))
            {
                PunctuationTokenFlags hyphenFlags = ClassifySingleWordLexicon(hyphenNorm);
                if (hyphenFlags != PunctuationTokenFlags.None)
                {
                    flags |= hyphenFlags;
                    flagsByToken[tokens[hyphenEndLocal].DocumentIndex] |= hyphenFlags;
                }
            }

            flagsByToken[docIdx] = flags;
            isSentenceStart = false;
        }

        // Pass A2: Greedy Longest-Match Word-Level Prefix Trie Scan (with optional 1-comma tolerance)
        var matches = new List<MweMatch>(2);
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != TokenKind.Word)
                continue;

            if (TryMatchLongestMwe(tokens, i, flagsByToken, out MweMatch match, out int matchedEndLocal))
            {
                matches.Add(match);
                i = matchedEndLocal;
            }
        }

        return matches;
    }

    private static PunctuationTokenFlags ClassifyPunctuationToken(Token tok)
    {
        if (tok.Text.Length != 1)
            return PunctuationTokenFlags.None;

        return tok.Text[0] switch
        {
            '«' or '„' or '‹' or '‘' => PunctuationTokenFlags.IsOpeningQuote,
            '»' or '”' or '›' or '’' => PunctuationTokenFlags.IsClosingQuote,
            '“' => PunctuationTokenFlags.IsOpeningQuote | PunctuationTokenFlags.IsClosingQuote,
            '"' or '\'' => PunctuationTokenFlags.IsStraightQuote,
            '(' or '[' or '{' or '<' => PunctuationTokenFlags.IsOpeningBracket,
            ')' or ']' or '}' or '>' => PunctuationTokenFlags.IsClosingBracket,
            '—' or '–' => PunctuationTokenFlags.IsEmOrEnDash,
            _ => PunctuationTokenFlags.None
        };
    }

    private PunctuationTokenFlags ClassifyMorphology(
        string norm,
        PackedUkTag[] packed,
        IReadOnlyList<MorphologicalEntry> entries)
    {
        PunctuationTokenFlags flags = PunctuationTokenFlags.None;
        bool hasVocativeNoun = false;
        bool hasNonVocativeReading = false;
        bool hasInterjectionReading = false;
        bool hasNonInterjectionReading = false;

        for (int i = 0; i < packed.Length; i++)
        {
            PackedUkTag p = packed[i];
            if (p.IsFiniteVerb)
                flags |= PunctuationTokenFlags.IsFiniteVerb;

            if (p.Pos == PartOfSpeech.Numeral)
                flags |= PunctuationTokenFlags.IsNumeral;

            if (p.Pos == PartOfSpeech.Interjection)
                hasInterjectionReading = true;
            else
                hasNonInterjectionReading = true;

            if (p.Pos == PartOfSpeech.Noun)
            {
                if ((p.Cases & CaseMask.Vocative) != CaseMask.None)
                    hasVocativeNoun = true;

                if ((p.Cases & ~CaseMask.Vocative) != CaseMask.None || p.Cases == CaseMask.None)
                    hasNonVocativeReading = true;

                if ((p.Cases & CaseMask.Nominative) != CaseMask.None)
                    flags |= PunctuationTokenFlags.IsNominativeNoun;
            }
            else
            {
                hasNonVocativeReading = true;

                if (p.Pos == PartOfSpeech.Pronoun && (p.Cases & CaseMask.Nominative) != CaseMask.None)
                    flags |= PunctuationTokenFlags.IsNominativeNoun;
            }
        }

        if (hasInterjectionReading && !hasNonInterjectionReading)
            flags |= PunctuationTokenFlags.IsInterjection;

        if (hasVocativeNoun)
        {
            flags |= PunctuationTokenFlags.IsVocativePossible;
            if (!hasNonVocativeReading)
                flags |= PunctuationTokenFlags.IsVocativeStrict;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag tag)
                continue;

            if (tag.PartOfSpeech == PartOfSpeech.Verb)
            {
                if (tag.Tense != GrammarTense.None)
                {
                    flags |= PunctuationTokenFlags.IsFiniteVerb;
                }
                else if (tag.Person != GrammarPerson.None || tag.Number != GrammarNumber.None)
                {
                    flags |= PunctuationTokenFlags.IsImperativeCandidate;
                }
                else if (MorphBitmaskCodec.IsStandardInfinitiveForm(norm.AsSpan()))
                {
                    flags |= PunctuationTokenFlags.IsInfinitive;
                }
                else if (norm.EndsWith("но", StringComparison.Ordinal) ||
                         norm.EndsWith("то", StringComparison.Ordinal))
                {
                    flags |= PunctuationTokenFlags.IsPredicativeAdverb | PunctuationTokenFlags.IsStrictModalPredicative;
                }

                if (IsCopularLemma(entries[i].Lemma))
                    flags |= PunctuationTokenFlags.IsCopula;

                if (_profile.SpeechAttributionVerbs.Contains(entries[i].Lemma))
                    flags |= PunctuationTokenFlags.IsSpeechReportingVerb;
            }
            else if (tag.PartOfSpeech == PartOfSpeech.Adverb && tag.Aspect != GrammarAspect.None)
            {
                // VESUM encodes дієприслівник (advp) as PartOfSpeech.Adverb with non-None Aspect
                flags |= PunctuationTokenFlags.IsGerund;
                if (_profile.AdverbializedGerunds.Contains(norm))
                    flags |= PunctuationTokenFlags.IsAdverbializedGerund;
            }
            else if (tag.PartOfSpeech == PartOfSpeech.Adjective &&
                     !_profile.StrictModalPredicatives.Contains(norm) &&
                     !_profile.StatePredicativeAdverbs.Contains(norm) &&
                     !norm.StartsWith("повин", StringComparison.Ordinal) &&
                     LooksLikeParticiple(norm, entries[i].Lemma))
            {
                flags |= PunctuationTokenFlags.IsParticiple;
            }

            string lemmaNorm = UkrainianWordNormalizer.NormalizeForLexicon(entries[i].Lemma);
            if (_profile.RelativeConnectives.Contains(lemmaNorm))
                flags |= PunctuationTokenFlags.IsRelativeConnective;
        }

        return flags;
    }

    private PunctuationTokenFlags ClassifySingleWordLexicon(string norm)
    {
        PunctuationTokenFlags flags = PunctuationTokenFlags.None;

        if (IsPersonalPronounSubject(norm))
            flags |= PunctuationTokenFlags.IsPersonalPronoun | PunctuationTokenFlags.IsNominativeNoun;

        if (_profile.DemonstrativeCorrelatives.Contains(norm))
            flags |= PunctuationTokenFlags.IsDemonstrativeCorrelative;

        if (_profile.SingleWordPredicativeCopulaCues.Contains(norm))
            flags |= PunctuationTokenFlags.IsPredicativeCopulaCue;

        if (_profile.GeneralizingWords.Contains(norm))
            flags |= PunctuationTokenFlags.IsGeneralizingWord;

        if (_profile.CoordinatingCopulativeConjunctions.Contains(norm))
            flags |= PunctuationTokenFlags.IsCoordinatingCopulative;

        if (_profile.SingleWordCoordinatingDisjunctive.Contains(norm))
            flags |= PunctuationTokenFlags.IsCoordinatingDisjunctive;

        if (_profile.SingleWordAdversativeConjunctions.Contains(norm))
            flags |= PunctuationTokenFlags.IsCoordinatingAdversative;

        if (_profile.SubordinatingConjunctions.Contains(norm))
            flags |= PunctuationTokenFlags.IsSubordinatingConjunction;

        if (_profile.RelativeConnectives.Contains(norm))
            flags |= PunctuationTokenFlags.IsRelativeConnective;

        if (_profile.ComparativeConjunctions.Contains(norm))
            flags |= PunctuationTokenFlags.IsComparativeConjunction;

        if (_profile.SingleWordAdditiveMarkers.Contains(norm))
            flags |= PunctuationTokenFlags.IsAdditiveMarker;

        if (_profile.SingleWordExplanatoryMarkers.Contains(norm))
            flags |= PunctuationTokenFlags.IsExplanatoryMarker;

        if (_profile.SingleWordDetachedObjectPrepositions.Contains(norm))
            flags |= PunctuationTokenFlags.IsDetachedObjectPreposition;

        if (_profile.SingleWordDerivedAdverbialPrepositions.Contains(norm))
            flags |= PunctuationTokenFlags.IsDerivedAdverbialPrep;

        if (_profile.SingleWordStrictParentheticals.Contains(norm))
            flags |= PunctuationTokenFlags.IsParentheticalStrict;

        if (_profile.SingleWordAmbiguousParentheticals.Contains(norm))
            flags |= PunctuationTokenFlags.IsParentheticalAmbiguous;

        if (_profile.NonParentheticalFalseFriends.Contains(norm))
            flags |= PunctuationTokenFlags.IsNonParentheticalFalseFriend;

        if (_profile.SingleWordAffirmativeNegativeWords.Contains(norm))
            flags |= PunctuationTokenFlags.IsResponseParticle;

        if (_profile.InterrogativeWords.Contains(norm))
            flags |= PunctuationTokenFlags.IsInterrogativeWord;

        if (_profile.DegreeOrNegationModifiers.Contains(norm))
            flags |= PunctuationTokenFlags.IsDegreeOrNegationModifier;

        if (_profile.StrictModalPredicatives.Contains(norm))
            flags |= PunctuationTokenFlags.IsPredicativeAdverb | PunctuationTokenFlags.IsStrictModalPredicative;
        else if (_profile.StatePredicativeAdverbs.Contains(norm))
            flags |= PunctuationTokenFlags.IsPredicativeAdverb;

        if (_profile.AbbreviationsNoDot.Contains(norm))
            flags |= PunctuationTokenFlags.IsAbbrevNoDot;

        if (_profile.AbbreviationsRequireDot.Contains(norm))
            flags |= PunctuationTokenFlags.IsAbbrevDotRequired;

        if (_profile.AdverbializedGerunds.Contains(norm))
            flags |= PunctuationTokenFlags.IsAdverbializedGerund;

        return flags;
    }

    private bool TryMatchLongestMwe(
        IReadOnlyList<Token> tokens,
        int startLocalIdx,
        PunctuationTokenFlags[] flagsByToken,
        out MweMatch match,
        out int matchedEndLocal)
    {
        MweTrieNode current = _mweRoot;
        matchedEndLocal = -1;

        MweKind bestKind = MweKind.None;
        PunctuationTokenFlags bestStartFlags = PunctuationTokenFlags.None;
        PunctuationTokenFlags bestInsideFlags = PunctuationTokenFlags.None;
        string bestPatternId = string.Empty;
        int bestCommaDocIdx = -1;

        int cursor = startLocalIdx;
        int steps = 0;
        int pendingCommaDocIdx = -1;
        int commasCrossed = 0;

        while (cursor < tokens.Count && steps < MaxTrieDepth)
        {
            Token tok = tokens[cursor];
            if (tok.IsWhitespaceOrNewLine)
            {
                cursor++;
                continue;
            }

            if (tok.Kind == TokenKind.Punctuation && tok.Text == "," && steps > 0 && commasCrossed == 0)
            {
                commasCrossed = 1;
                pendingCommaDocIdx = tok.DocumentIndex;
                cursor++;
                continue;
            }

            if (tok.Kind != TokenKind.Word)
                break;

            string norm;
            int wordEndLocal;
            if (TryReadUnmergedHyphenatedWord(tokens, cursor, out string hyphenNorm, out int hyphenEndLocal) &&
                current.Children.ContainsKey(hyphenNorm))
            {
                norm = hyphenNorm;
                wordEndLocal = hyphenEndLocal;
            }
            else
            {
                norm = UkrainianWordNormalizer.NormalizeForLexicon(tok.NormalizedText);
                wordEndLocal = cursor;
            }

            if (!current.Children.TryGetValue(norm, out MweTrieNode? next))
                break;

            current = next;
            steps++;

            if (current.Kind != MweKind.None && (commasCrossed == 0 || current.AllowInternalComma))
            {
                matchedEndLocal = wordEndLocal;
                bestKind = current.Kind;
                bestStartFlags = current.StartFlags;
                bestInsideFlags = current.InsideFlags;
                bestPatternId = current.CanonicalPatternId!;
                bestCommaDocIdx = pendingCommaDocIdx;
            }

            cursor = wordEndLocal + 1;
        }

        if (matchedEndLocal <= startLocalIdx || bestKind == MweKind.None)
        {
            match = default;
            return false;
        }

        int startDocIdx = tokens[startLocalIdx].DocumentIndex;
        int endDocIdx = tokens[matchedEndLocal].DocumentIndex;

        flagsByToken[startDocIdx] |= bestStartFlags;
        for (int k = startLocalIdx + 1; k <= matchedEndLocal; k++)
        {
            if (tokens[k].Kind == TokenKind.Word && (uint)tokens[k].DocumentIndex < (uint)flagsByToken.Length)
                flagsByToken[tokens[k].DocumentIndex] |= bestInsideFlags;
        }

        match = new MweMatch(startDocIdx, endDocIdx, bestKind, bestCommaDocIdx, bestPatternId);
        return true;
    }

    private bool TryReadUnmergedHyphenatedWord(
        IReadOnlyList<Token> tokens,
        int index,
        out string combined,
        out int endLocalIndex)
    {
        if (index + 2 < tokens.Count &&
            tokens[index].Kind == TokenKind.Word &&
            tokens[index + 1] is { Kind: TokenKind.Punctuation, Text: "-" or "\u2010" or "\u2011" } sep &&
            sep.HasTrait(TokenTraits.AdjacentToPrevious) &&
            tokens[index + 2] is { Kind: TokenKind.Word } right &&
            right.HasTrait(TokenTraits.AdjacentToPrevious))
        {
            string leftNorm = UkrainianWordNormalizer.NormalizeForLexicon(tokens[index].NormalizedText);
            string rightNorm = UkrainianWordNormalizer.NormalizeForLexicon(right.NormalizedText);
            if (leftNorm.Length + 1 + rightNorm.Length <= 64)
            {
                string candidate = $"{leftNorm}-{rightNorm}";
                if (IsKnownSingleWordPattern(candidate))
                {
                    combined = candidate;
                    endLocalIndex = index + 2;
                    return true;
                }
            }
        }

        combined = string.Empty;
        endLocalIndex = index;
        return false;
    }

    private bool IsKnownSingleWordPattern(string candidate) =>
        _profile.SingleWordStrictParentheticals.Contains(candidate) ||
        _profile.SingleWordAmbiguousParentheticals.Contains(candidate) ||
        _profile.NonParentheticalFalseFriends.Contains(candidate) ||
        _profile.SingleWordExplanatoryMarkers.Contains(candidate) ||
        _profile.SingleWordAdditiveMarkers.Contains(candidate);

    private bool IsCopularLemma(string lemma) =>
        _agreementProfile is not null
            ? _agreementProfile.CopularVerbLemmas.Contains(lemma)
            : _fallbackCopulas.Contains(lemma);

    private bool IsPersonalPronounSubject(string norm) =>
        _agreementProfile is not null
            ? _agreementProfile.PersonalPronouns.ContainsKey(norm)
            : _fallbackPersonalPronouns.Contains(norm);

    private static bool LooksLikeParticiple(string norm, string lemma)
    {
        for (int i = 0; i < _participleLemmaSuffixes.Length; i++)
        {
            string suffix = _participleLemmaSuffixes[i];
            if (lemma.Length > suffix.Length + 2 && lemma.EndsWith(suffix, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static MweTrieNode BuildMweTrie(PunctuationProfile profile)
    {
        var root = new MweTrieNode();

        InsertSet(
            root,
            profile.StrictParentheticals,
            MweKind.MultiWordParenthetical,
            PunctuationTokenFlags.IsParentheticalStrict | PunctuationTokenFlags.InsideMultiWordParenthetical,
            PunctuationTokenFlags.InsideMultiWordParenthetical,
            allowInternalComma: false);

        InsertSet(
            root,
            profile.AmbiguousParentheticals,
            MweKind.MultiWordParenthetical,
            PunctuationTokenFlags.IsParentheticalAmbiguous | PunctuationTokenFlags.InsideMultiWordParenthetical,
            PunctuationTokenFlags.InsideMultiWordParenthetical,
            allowInternalComma: false);

        InsertSet(
            root,
            profile.DerivedAdverbialPrepositions,
            MweKind.DerivedAdverbialPreposition,
            PunctuationTokenFlags.IsDerivedAdverbialPrep,
            PunctuationTokenFlags.None,
            allowInternalComma: false);

        InsertSet(
            root,
            profile.DetachedObjectPrepositions,
            MweKind.DetachedObjectPreposition,
            PunctuationTokenFlags.IsDetachedObjectPreposition,
            PunctuationTokenFlags.None,
            allowInternalComma: false);

        InsertSet(
            root,
            profile.ExplanatoryMarkers,
            MweKind.ExplanatoryMarker,
            PunctuationTokenFlags.IsExplanatoryMarker,
            PunctuationTokenFlags.None,
            allowInternalComma: true);

        InsertSet(
            root,
            profile.AdditiveMarkers,
            MweKind.AdditiveMarker,
            PunctuationTokenFlags.IsAdditiveMarker,
            PunctuationTokenFlags.None,
            allowInternalComma: true);

        InsertSet(
            root,
            profile.CoordinatingDisjunctiveConjunctions,
            MweKind.CoordinatingDisjunctive,
            PunctuationTokenFlags.IsCoordinatingDisjunctive,
            PunctuationTokenFlags.None,
            allowInternalComma: false);

        InsertSet(
            root,
            profile.AdversativeConjunctions,
            MweKind.AdversativeConjunction,
            PunctuationTokenFlags.IsCoordinatingAdversative,
            PunctuationTokenFlags.None,
            allowInternalComma: false);

        InsertSet(
            root,
            profile.PredicativeCopulaCues,
            MweKind.PredicativeCopulaCue,
            PunctuationTokenFlags.IsPredicativeCopulaCue | PunctuationTokenFlags.IsDemonstrativeCorrelative,
            PunctuationTokenFlags.None,
            allowInternalComma: false);

        InsertSet(
            root,
            profile.PairedConjunctionOpenings,
            MweKind.PairedConjunctionOpening,
            PunctuationTokenFlags.InsidePairedConjOpening,
            PunctuationTokenFlags.InsidePairedConjOpening,
            allowInternalComma: false);

        InsertSet(
            root,
            profile.PairedConjunctionClosings,
            MweKind.PairedConjunctionClosing,
            PunctuationTokenFlags.InsidePairedConjClosing,
            PunctuationTokenFlags.InsidePairedConjClosing,
            allowInternalComma: true);

        InsertSet(
            root,
            profile.CompoundSubordinatingConjunctions,
            MweKind.CompoundSubordinator,
            PunctuationTokenFlags.IsSubordinatingConjunction | PunctuationTokenFlags.InsideCompoundSubordinator,
            PunctuationTokenFlags.InsideCompoundSubordinator,
            allowInternalComma: true);

        InsertSet(
            root,
            profile.VerbHeadedNonCommaIdioms,
            MweKind.NonCommaIdiom,
            PunctuationTokenFlags.InsideNonCommaIdiom,
            PunctuationTokenFlags.InsideNonCommaIdiom,
            allowInternalComma: true);

        InsertSet(
            root,
            profile.FixedNonCommaIdioms,
            MweKind.NonCommaIdiom,
            PunctuationTokenFlags.InsideNonCommaIdiom,
            PunctuationTokenFlags.InsideNonCommaIdiom,
            allowInternalComma: true);

        return root;
    }

    private static void InsertSet(
        MweTrieNode root,
        FrozenSet<string> phrases,
        MweKind kind,
        PunctuationTokenFlags startFlags,
        PunctuationTokenFlags insideFlags,
        bool allowInternalComma)
    {
        foreach (string phrase in phrases)
        {
            if (!phrase.Contains(' ', StringComparison.Ordinal))
                continue;

            string[] parts = phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || parts.Length > MaxTrieDepth)
                continue;

            MweTrieNode node = root;
            for (int i = 0; i < parts.Length; i++)
            {
                if (!node.Children.TryGetValue(parts[i], out MweTrieNode? child))
                {
                    child = new MweTrieNode();
                    node.Children[parts[i]] = child;
                }

                node = child;
            }

            node.Kind = kind;
            node.StartFlags = startFlags;
            node.InsideFlags = insideFlags;
            node.CanonicalPatternId = phrase;
            node.AllowInternalComma = allowInternalComma;
        }
    }

    private sealed class MweTrieNode
    {
        public Dictionary<string, MweTrieNode> Children { get; } = new(StringComparer.Ordinal);
        public MweKind Kind { get; set; }
        public PunctuationTokenFlags StartFlags { get; set; }
        public PunctuationTokenFlags InsideFlags { get; set; }
        public string? CanonicalPatternId { get; set; }
        public bool AllowInternalComma { get; set; }
    }
}
