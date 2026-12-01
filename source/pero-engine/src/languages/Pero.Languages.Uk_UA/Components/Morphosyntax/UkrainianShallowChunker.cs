using System.Collections.Frozen;
using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Morphosyntax;

/// <summary>
/// Deterministic single-pass O(N) Ukrainian shallow constituent chunker partitioning each sentence
/// into clauses and identifying Prepositional Phrases (PP), Numeral Phrases (NumP), Noun Phrases (NP),
/// and Verb Phrases (Modal/Infinitive &amp; Subject-Verb VP), including OOV wildcard slots for
/// bidirectional context-aware spell-checking.
/// </summary>
public sealed class UkrainianShallowChunker
{
    private const int MaxModifiersPerNominalPhrase = 4;
    private const int MaxSubjectVerbInterveners = 2;

    private static readonly FrozenSet<string> _strictRelativeClausePronounLemmas =
        new HashSet<string>(StringComparer.Ordinal) { "який", "котрий", "чий" }.ToFrozenSet(StringComparer.Ordinal);

    private readonly MorphologyAgreementProfile _profile;
    private readonly IUkrainianSegmentationProfile? _segmentationProfile;

    public UkrainianShallowChunker(
        MorphologyAgreementProfile profile,
        IUkrainianSegmentationProfile? segmentationProfile = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
        _segmentationProfile = segmentationProfile;
    }

    public IReadOnlyList<SyntacticChunk> ChunkSentence(
        Sentence sentence,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask) =>
        ChunkSentence(sentence, packedTagsByToken, knownMask, candidatesByToken: null);

    public IReadOnlyList<SyntacticChunk> ChunkSentence(
        Sentence sentence,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask,
        IReadOnlyList<MorphologicalEntry>[]? candidatesByToken)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(packedTagsByToken);
        ArgumentNullException.ThrowIfNull(knownMask);

        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count == 0)
            return [];

        var chunks = new List<SyntacticChunk>(6);
        var clauses = SplitIntoClauses(tokens, packedTagsByToken, knownMask);

        for (int c = 0; c < clauses.Count; c++)
        {
            (int clauseStart, int clauseEnd) = clauses[c];
            ChunkClause(
                sentence.SentenceIndex,
                c,
                tokens,
                clauseStart,
                clauseEnd,
                packedTagsByToken,
                knownMask,
                candidatesByToken,
                chunks);
        }

        return chunks;
    }

    private List<(int Start, int EndExclusive)> SplitIntoClauses(
        IReadOnlyList<Token> tokens,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask)
    {
        var clauses = new List<(int, int)>(4);
        int clauseStart = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;

            if (tok.Kind is TokenKind.Punctuation or TokenKind.Symbol)
            {
                if (tok.Text == "," && IsCoordinatedAdjectiveComma(tokens, i, packedTagsByToken, knownMask))
                    continue;

                if (i > clauseStart)
                    clauses.Add((clauseStart, i));

                clauseStart = i + 1;
                continue;
            }

            if (tok.Kind == TokenKind.Word)
            {
                string norm = UkrainianWordNormalizer.NormalizeForLexicon(tok.NormalizedText);
                if (_profile.ClauseBoundaryConjunctions.Contains(norm) &&
                    !IsStrictlyNominalOrVerbal(packedTagsByToken, tok.DocumentIndex))
                {
                    if (i > clauseStart)
                        clauses.Add((clauseStart, i));

                    clauseStart = i + 1;
                }
            }
        }

        if (clauseStart < tokens.Count)
            clauses.Add((clauseStart, tokens.Count));

        return clauses;
    }

    private void ChunkClause(
        int sentenceIndex,
        int clauseIndex,
        IReadOnlyList<Token> tokens,
        int start,
        int endExclusive,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask,
        IReadOnlyList<MorphologicalEntry>[]? candidatesByToken,
        List<SyntacticChunk> chunks)
    {
        var prepositionedTokenIndices = new HashSet<int>();
        var numeralGovernedTokenIndices = new HashSet<int>();
        int i = start;

        // Pass 1: Nominal & Modal/Infinitive Constituents (PP, NumP, NP, Modal-VP)
        while (i < endExclusive)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word)
            {
                i++;
                continue;
            }

            string norm = UkrainianWordNormalizer.NormalizeForLexicon(tok.NormalizedText);
            PackedUkTag[] tags = GetTags(packedTagsByToken, tok.DocumentIndex);
            bool isKnown = IsKnown(knownMask, tok.DocumentIndex);

            // 1. Prepositional Phrase: Prep + [Adv*] + [Adj (, | і | та)*]* + [Noun | Pron | OOV]
            if (isKnown &&
                HasPos(tags, PartOfSpeech.Preposition) &&
                _profile.PrepositionCases.TryGetValue(norm, out GrammarCase[]? allowedCases) &&
                !IsAbbreviationWithDot(tokens, i, endExclusive, packedTagsByToken))
            {
                CaseMask prepCaseMask = MorphBitmaskCodec.ToCaseMask(allowedCases);
                NominalTailResult tail = ConsumeNominalTail(
                    tokens,
                    i + 1,
                    endExclusive,
                    packedTagsByToken,
                    knownMask,
                    allowPronounHead: true,
                    prepCaseMask,
                    candidatesByToken);

                if (tail.EndLocalIndex > i && (tail.HeadTokenDocIndex >= 0 || tail.OovTokenDocIndex >= 0))
                {
                    int headDoc = tail.HeadTokenDocIndex >= 0 ? tail.HeadTokenDocIndex : tail.OovTokenDocIndex;
                    chunks.Add(new SyntacticChunk(
                        SyntacticChunkKind.PrepositionalPhrase,
                        sentenceIndex,
                        clauseIndex,
                        tok.DocumentIndex,
                        tokens[tail.EndLocalIndex].DocumentIndex,
                        GovernorTokenDocIndex: tok.DocumentIndex,
                        HeadTokenDocIndex: headDoc,
                        ModifierTokenDocIndices: tail.Modifiers,
                        ContainsOovSlot: tail.OovTokenDocIndex >= 0,
                        OovTokenDocIndex: tail.OovTokenDocIndex,
                        GoverningCaseMask: prepCaseMask,
                        HasCoordinatedModifiers: tail.HasCoordinatedModifiers));

                    for (int k = i; k <= tail.EndLocalIndex; k++)
                    {
                        if (tokens[k].Kind == TokenKind.Word)
                            prepositionedTokenIndices.Add(tokens[k].DocumentIndex);
                    }

                    i = tail.EndLocalIndex + 1;
                    continue;
                }
            }

            // 2. Numeral Phrase: Num + [Adv*] + [Adj*] + [Noun | OOV]
            if (isKnown &&
                _profile.NumeralAgreements.TryGetValue(norm, out NumeralExpectation? numExp) &&
                !IsAbbreviationWithDot(tokens, i, endExclusive, packedTagsByToken))
            {
                int nextWordLocal = FindNextWordInClause(tokens, i + 1, endExclusive);
                if (nextWordLocal >= 0)
                {
                    string nextNorm = UkrainianWordNormalizer.NormalizeForLexicon(tokens[nextWordLocal].NormalizedText);
                    PackedUkTag[] nextTags = GetTags(packedTagsByToken, tokens[nextWordLocal].DocumentIndex);
                    if (_profile.NumeralAgreements.ContainsKey(nextNorm) || HasPos(nextTags, PartOfSpeech.Numeral))
                    {
                        i = nextWordLocal;
                        continue;
                    }
                }

                NominalTailResult tail = ConsumeNominalTail(
                    tokens,
                    i + 1,
                    endExclusive,
                    packedTagsByToken,
                    knownMask,
                    allowPronounHead: false,
                    CaseMask.None,
                    candidatesByToken: null);

                if (tail.EndLocalIndex > i && (tail.HeadTokenDocIndex >= 0 || tail.OovTokenDocIndex >= 0))
                {
                    int headDoc = tail.HeadTokenDocIndex >= 0 ? tail.HeadTokenDocIndex : tail.OovTokenDocIndex;
                    chunks.Add(new SyntacticChunk(
                        SyntacticChunkKind.NumeralPhrase,
                        sentenceIndex,
                        clauseIndex,
                        tok.DocumentIndex,
                        tokens[tail.EndLocalIndex].DocumentIndex,
                        GovernorTokenDocIndex: tok.DocumentIndex,
                        HeadTokenDocIndex: headDoc,
                        ModifierTokenDocIndices: tail.Modifiers,
                        ContainsOovSlot: tail.OovTokenDocIndex >= 0,
                        OovTokenDocIndex: tail.OovTokenDocIndex,
                        GoverningCaseMask: MorphBitmaskCodec.ToCaseMask(numExp.Cases),
                        HasCoordinatedModifiers: tail.HasCoordinatedModifiers));

                    for (int k = i; k <= tail.EndLocalIndex; k++)
                    {
                        if (tokens[k].Kind == TokenKind.Word)
                            numeralGovernedTokenIndices.Add(tokens[k].DocumentIndex);
                    }

                    i = tail.EndLocalIndex + 1;
                    continue;
                }
            }

            // 3. Modal/Predicative + [не?] + [Verb | OOV]
            if (isKnown && _profile.InfinitiveGoverningPredicates.Contains(norm))
            {
                int verbLocal = FindModalTargetVerb(tokens, i + 1, endExclusive, packedTagsByToken, knownMask);
                if (verbLocal > i)
                {
                    Token verbTok = tokens[verbLocal];
                    bool isOovVerb = !IsKnown(knownMask, verbTok.DocumentIndex);
                    chunks.Add(new SyntacticChunk(
                        SyntacticChunkKind.VerbPhrase,
                        sentenceIndex,
                        clauseIndex,
                        tok.DocumentIndex,
                        verbTok.DocumentIndex,
                        GovernorTokenDocIndex: tok.DocumentIndex,
                        HeadTokenDocIndex: verbTok.DocumentIndex,
                        ModifierTokenDocIndices: [],
                        ContainsOovSlot: isOovVerb,
                        OovTokenDocIndex: isOovVerb ? verbTok.DocumentIndex : -1,
                        GoverningCaseMask: CaseMask.None));

                    i = verbLocal + 1;
                    continue;
                }
            }

            // 4. Noun Phrase: [Adj/OOV]+ + [Noun | OOV]
            if ((!isKnown || (HasPos(tags, PartOfSpeech.Adjective) && !HasPos(tags, PartOfSpeech.Verb))) &&
                !IsAbbreviationWithDot(tokens, i, endExclusive, packedTagsByToken))
            {
                NominalTailResult tail = ConsumeNominalTail(
                    tokens,
                    i,
                    endExclusive,
                    packedTagsByToken,
                    knownMask,
                    allowPronounHead: false,
                    CaseMask.None,
                    candidatesByToken: null);

                bool hasModifiersAndHead =
                    tail.EndLocalIndex > i &&
                    tail.Modifiers.Count > 0 &&
                    (tail.HeadTokenDocIndex >= 0 || tail.OovTokenDocIndex >= 0);

                if (hasModifiersAndHead)
                {
                    int headDoc = tail.HeadTokenDocIndex >= 0 ? tail.HeadTokenDocIndex : tail.OovTokenDocIndex;
                    chunks.Add(new SyntacticChunk(
                        SyntacticChunkKind.NounPhrase,
                        sentenceIndex,
                        clauseIndex,
                        tok.DocumentIndex,
                        tokens[tail.EndLocalIndex].DocumentIndex,
                        GovernorTokenDocIndex: headDoc,
                        HeadTokenDocIndex: headDoc,
                        ModifierTokenDocIndices: tail.Modifiers,
                        ContainsOovSlot: tail.OovTokenDocIndex >= 0,
                        OovTokenDocIndex: tail.OovTokenDocIndex,
                        GoverningCaseMask: CaseMask.None,
                        HasCoordinatedModifiers: tail.HasCoordinatedModifiers));

                    i = tail.EndLocalIndex + 1;
                    continue;
                }
            }

            i++;
        }

        // Pass 2: Clause Subject + Finite Verb (or OOV Verb) pairs
        DetectSubjectVerbPhrases(
            sentenceIndex,
            clauseIndex,
            tokens,
            start,
            endExclusive,
            packedTagsByToken,
            knownMask,
            prepositionedTokenIndices,
            numeralGovernedTokenIndices,
            chunks);
    }

    private void DetectSubjectVerbPhrases(
        int sentenceIndex,
        int clauseIndex,
        IReadOnlyList<Token> tokens,
        int start,
        int endExclusive,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask,
        HashSet<int> prepositionedTokenIndices,
        HashSet<int> numeralGovernedTokenIndices,
        List<SyntacticChunk> chunks)
    {
        for (int i = start; i < endExclusive; i++)
        {
            Token subj = tokens[i];
            if (subj.Kind != TokenKind.Word || !IsKnown(knownMask, subj.DocumentIndex))
                continue;

            if (prepositionedTokenIndices.Contains(subj.DocumentIndex) ||
                numeralGovernedTokenIndices.Contains(subj.DocumentIndex) ||
                IsAbbreviationWithDot(tokens, i, endExclusive, packedTagsByToken))
            {
                continue;
            }

            string subjNorm = UkrainianWordNormalizer.NormalizeForLexicon(subj.NormalizedText);
            PackedUkTag[] subjTags = GetTags(packedTagsByToken, subj.DocumentIndex);

            bool isPersonalPronounSubject = _profile.PersonalPronouns.ContainsKey(subjNorm);
            bool isCandidateNounSubject = !isPersonalPronounSubject &&
                                          !_profile.PronounForms.Contains(subjNorm) &&
                                          !_profile.InfinitiveGoverningPredicates.Contains(subjNorm) &&
                                          HasNominativeNounTag(subjTags);

            if (!isPersonalPronounSubject && !isCandidateNounSubject)
                continue;

            int verbLocal = FindFollowingClauseVerbOrOov(tokens, i + 1, endExclusive, packedTagsByToken, knownMask);
            if (verbLocal < 0)
                continue;

            Token verbTok = tokens[verbLocal];
            bool isOovVerb = !IsKnown(knownMask, verbTok.DocumentIndex);
            bool precededByCoord = HasPrecedingCoordinatedNominalInClause(tokens, start, i, packedTagsByToken, knownMask);

            chunks.Add(new SyntacticChunk(
                SyntacticChunkKind.VerbPhrase,
                sentenceIndex,
                clauseIndex,
                subj.DocumentIndex,
                verbTok.DocumentIndex,
                GovernorTokenDocIndex: subj.DocumentIndex,
                HeadTokenDocIndex: verbTok.DocumentIndex,
                ModifierTokenDocIndices: [],
                ContainsOovSlot: isOovVerb,
                OovTokenDocIndex: isOovVerb ? verbTok.DocumentIndex : -1,
                GoverningCaseMask: CaseMask.Nominative,
                PrecededByCoordinatingConjunction: precededByCoord));
        }
    }

    private NominalTailResult ConsumeNominalTail(
        IReadOnlyList<Token> tokens,
        int startLocalIndex,
        int endExclusive,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask,
        bool allowPronounHead,
        CaseMask prepCaseMask,
        IReadOnlyList<MorphologicalEntry>[]? candidatesByToken)
    {
        var modifiers = new List<int>(3);
        int headTokenDocIndex = -1;
        int oovTokenDocIndex = -1;
        int lastAcceptedLocal = -1;
        bool sawOov = false;
        bool hasCoordinatedModifiers = false;

        for (int j = startLocalIndex; j < endExclusive; j++)
        {
            Token t = tokens[j];
            if (t.IsWhitespaceOrNewLine)
                continue;

            if (t.Kind == TokenKind.Punctuation)
            {
                if (t.Text == "," && modifiers.Count > 0 && IsCoordinatedAdjectiveComma(tokens, j, packedTagsByToken, knownMask))
                {
                    hasCoordinatedModifiers = true;
                    continue;
                }

                break;
            }

            if (t.Kind != TokenKind.Word)
                break;

            if (IsAbbreviationWithDot(tokens, j, endExclusive, packedTagsByToken))
                break;

            string norm = UkrainianWordNormalizer.NormalizeForLexicon(t.NormalizedText);
            bool isKnown = IsKnown(knownMask, t.DocumentIndex);

            if (!isKnown)
            {
                if (sawOov)
                    break;

                sawOov = true;
                oovTokenDocIndex = t.DocumentIndex;
                lastAcceptedLocal = j;

                int nextWord = FindNextWordInClause(tokens, j + 1, endExclusive);
                if (nextWord >= 0 &&
                    IsKnown(knownMask, tokens[nextWord].DocumentIndex) &&
                    !IsAbbreviationWithDot(tokens, nextWord, endExclusive, packedTagsByToken) &&
                    IsNominalHeadCandidate(tokens[nextWord], packedTagsByToken, allowPronounHead: false))
                {
                    modifiers.Add(t.DocumentIndex);
                    continue;
                }

                break;
            }

            PackedUkTag[] tags = GetTags(packedTagsByToken, t.DocumentIndex);
            if (tags.Length == 0)
                break;

            if (_profile.DegreeAdverbs.Contains(norm) && HasPos(tags, PartOfSpeech.Adverb))
                continue;

            if (modifiers.Count > 0 && _profile.CoordinatingConjunctions.Contains(norm))
            {
                int afterConj = FindNextWordInClause(tokens, j + 1, endExclusive);
                if (afterConj >= 0 && IsAdjectiveLikeToken(tokens[afterConj], packedTagsByToken, knownMask))
                {
                    hasCoordinatedModifiers = true;
                    continue;
                }

                break;
            }

            // Relative pronoun inside a prepositional phrase ("кімната, у якій студент читає") acts as PP head
            if (prepCaseMask != CaseMask.None &&
                modifiers.Count == 0 &&
                candidatesByToken is not null &&
                IsPrepositionalRelativePronounHead(
                    tokens,
                    j,
                    endExclusive,
                    t,
                    tags,
                    prepCaseMask,
                    packedTagsByToken,
                    knownMask,
                    candidatesByToken))
            {
                headTokenDocIndex = t.DocumentIndex;
                lastAcceptedLocal = j;
                break;
            }

            if (IsNominalHeadCandidate(t, packedTagsByToken, allowPronounHead))
            {
                bool alsoAdjective = HasPos(tags, PartOfSpeech.Adjective);

                if (alsoAdjective && modifiers.Count < MaxModifiersPerNominalPhrase)
                {
                    int nextWord = FindNextWordInClause(tokens, j + 1, endExclusive);
                    if (nextWord >= 0 &&
                        !IsAbbreviationWithDot(tokens, nextWord, endExclusive, packedTagsByToken) &&
                        IsKnown(knownMask, tokens[nextWord].DocumentIndex) &&
                        IsNominalHeadCandidate(tokens[nextWord], packedTagsByToken, allowPronounHead: false))
                    {
                        modifiers.Add(t.DocumentIndex);
                        lastAcceptedLocal = j;
                        continue;
                    }
                }

                headTokenDocIndex = t.DocumentIndex;
                lastAcceptedLocal = j;
                break;
            }

            if (HasPos(tags, PartOfSpeech.Adjective) &&
                !HasPos(tags, PartOfSpeech.Verb) &&
                modifiers.Count < MaxModifiersPerNominalPhrase)
            {
                modifiers.Add(t.DocumentIndex);
                lastAcceptedLocal = j;
                continue;
            }

            break;
        }

        return new NominalTailResult(modifiers, headTokenDocIndex, oovTokenDocIndex, lastAcceptedLocal, hasCoordinatedModifiers);
    }

    private static bool IsPrepositionalRelativePronounHead(
        IReadOnlyList<Token> tokens,
        int localIdx,
        int endExclusive,
        Token relTok,
        PackedUkTag[] relTags,
        CaseMask prepCaseMask,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken)
    {
        if ((uint)relTok.DocumentIndex >= (uint)candidatesByToken.Length ||
            !HasPos(relTags, PartOfSpeech.Adjective) ||
            HasPos(relTags, PartOfSpeech.Noun))
        {
            return false;
        }

        IReadOnlyList<MorphologicalEntry> entries = candidatesByToken[relTok.DocumentIndex];
        bool isRelativePronoun = false;
        for (int e = 0; e < entries.Count; e++)
        {
            if (_strictRelativeClausePronounLemmas.Contains(entries[e].Lemma))
            {
                isRelativePronoun = true;
                break;
            }
        }

        if (!isRelativePronoun)
            return false;

        bool satisfiesPrep = false;
        for (int i = 0; i < relTags.Length; i++)
        {
            if (relTags[i].Pos == PartOfSpeech.Adjective && (relTags[i].Cases & prepCaseMask) != CaseMask.None)
            {
                satisfiesPrep = true;
                break;
            }
        }

        if (!satisfiesPrep)
            return false;

        int nextWord = FindNextWordInClause(tokens, localIdx + 1, endExclusive);
        if (nextWord < 0 || !IsKnown(knownMask, tokens[nextWord].DocumentIndex))
            return false;

        PackedUkTag[] nextTags = GetTags(packedTagsByToken, tokens[nextWord].DocumentIndex);
        if (HasPos(nextTags, PartOfSpeech.Verb))
            return true;

        if (!HasPos(nextTags, PartOfSpeech.Noun) || !HasAnyCase(nextTags, CaseMask.Nominative))
            return false;

        for (int a = 0; a < relTags.Length; a++)
        {
            PackedUkTag adjTag = relTags[a];
            if (adjTag.Pos != PartOfSpeech.Adjective || (adjTag.Cases & prepCaseMask) == CaseMask.None)
                continue;

            var narrowedAdj = new PackedUkTag(
                (adjTag.RawBits & ~(0x7Fu << PackedUkTag.CaseShift)) |
                ((uint)(adjTag.Cases & prepCaseMask) << PackedUkTag.CaseShift));

            for (int n = 0; n < nextTags.Length; n++)
            {
                if (nextTags[n].Pos == PartOfSpeech.Noun &&
                    MorphBitmaskCodec.UnifyAdjectiveNoun(narrowedAdj, nextTags[n]))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private int FindModalTargetVerb(
        IReadOnlyList<Token> tokens,
        int startLocal,
        int endExclusive,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask)
    {
        int skippedParticles = 0;

        for (int j = startLocal; j < endExclusive; j++)
        {
            Token t = tokens[j];
            if (t.IsWhitespaceOrNewLine)
                continue;

            if (t.Kind != TokenKind.Word)
                return -1;

            string norm = UkrainianWordNormalizer.NormalizeForLexicon(t.NormalizedText);
            if (skippedParticles == 0 && string.Equals(norm, "не", StringComparison.Ordinal))
            {
                skippedParticles++;
                continue;
            }

            if (!IsKnown(knownMask, t.DocumentIndex))
                return j;

            PackedUkTag[] tags = GetTags(packedTagsByToken, t.DocumentIndex);
            return HasPos(tags, PartOfSpeech.Verb) ? j : -1;
        }

        return -1;
    }

    private int FindFollowingClauseVerbOrOov(
        IReadOnlyList<Token> tokens,
        int startLocal,
        int endExclusive,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask)
    {
        int interveners = 0;

        for (int j = startLocal; j < endExclusive; j++)
        {
            Token t = tokens[j];
            if (t.IsWhitespaceOrNewLine)
                continue;

            if (t.Kind != TokenKind.Word)
                return -1;

            if (!IsKnown(knownMask, t.DocumentIndex))
                return j;

            string norm = UkrainianWordNormalizer.NormalizeForLexicon(t.NormalizedText);
            PackedUkTag[] tags = GetTags(packedTagsByToken, t.DocumentIndex);

            if (HasFiniteVerbTag(tags))
                return j;

            bool isSafeIntervener =
                _profile.InterveningParticles.Contains(norm) ||
                _profile.DegreeAdverbs.Contains(norm) ||
                IsStrictlyPos(tags, PartOfSpeech.Adverb) ||
                IsStrictlyPos(tags, PartOfSpeech.Particle);

            if (isSafeIntervener && interveners < MaxSubjectVerbInterveners)
            {
                interveners++;
                continue;
            }

            return -1;
        }

        return -1;
    }

    private bool HasPrecedingCoordinatedNominalInClause(
        IReadOnlyList<Token> tokens,
        int clauseStart,
        int subjectLocalIdx,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask)
    {
        bool sawConjunction = false;

        for (int k = subjectLocalIdx - 1; k >= clauseStart; k--)
        {
            Token t = tokens[k];
            if (t.IsWhitespaceOrNewLine)
                continue;

            if (t.Kind != TokenKind.Word)
                break;

            string norm = UkrainianWordNormalizer.NormalizeForLexicon(t.NormalizedText);
            if (!sawConjunction)
            {
                if (_profile.CoordinatingConjunctions.Contains(norm))
                {
                    sawConjunction = true;
                    continue;
                }

                if (IsKnown(knownMask, t.DocumentIndex) && HasPos(GetTags(packedTagsByToken, t.DocumentIndex), PartOfSpeech.Adjective))
                    continue;

                return false;
            }

            if (IsKnown(knownMask, t.DocumentIndex))
            {
                PackedUkTag[] prevTags = GetTags(packedTagsByToken, t.DocumentIndex);
                if (HasPos(prevTags, PartOfSpeech.Noun) ||
                    HasPos(prevTags, PartOfSpeech.Pronoun) ||
                    _profile.PersonalPronouns.ContainsKey(norm))
                {
                    return true;
                }
            }

            return false;
        }

        return false;
    }

    private bool IsNominalHeadCandidate(Token token, PackedUkTag[][] packedTagsByToken, bool allowPronounHead)
    {
        string norm = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
        if (_profile.PronounForms.Contains(norm))
            return allowPronounHead;

        PackedUkTag[] tags = GetTags(packedTagsByToken, token.DocumentIndex);
        if (tags.Length == 0)
            return false;

        if (HasPos(tags, PartOfSpeech.Noun))
            return true;

        return allowPronounHead && HasPos(tags, PartOfSpeech.Pronoun);
    }

    private static bool IsCoordinatedAdjectiveComma(
        IReadOnlyList<Token> tokens,
        int commaIndex,
        PackedUkTag[][] packedTagsByToken,
        bool[] knownMask)
    {
        int prevWord = FindPreviousWord(tokens, commaIndex - 1);
        int nextWord = FindNextWordInClause(tokens, commaIndex + 1, tokens.Count);

        if (prevWord < 0 || nextWord < 0)
            return false;

        return IsAdjectiveLikeToken(tokens[prevWord], packedTagsByToken, knownMask) &&
               IsAdjectiveLikeToken(tokens[nextWord], packedTagsByToken, knownMask);
    }

    private static bool IsAdjectiveLikeToken(Token token, PackedUkTag[][] packedTagsByToken, bool[] knownMask)
    {
        if (!IsKnown(knownMask, token.DocumentIndex))
            return false;

        PackedUkTag[] tags = GetTags(packedTagsByToken, token.DocumentIndex);
        return HasPos(tags, PartOfSpeech.Adjective) && !HasPos(tags, PartOfSpeech.Verb);
    }

    /// <summary>
    /// Distinguishes genuine dot-terminated abbreviations ("м.", "вул.", "проф.", "грн.")
    /// from normal sentence-final words before a terminal period ("книга.", "місто.").
    /// </summary>
    private bool IsAbbreviationWithDot(
        IReadOnlyList<Token> tokens,
        int localIndex,
        int clauseEndExclusive,
        PackedUkTag[][] packedTagsByToken)
    {
        if (localIndex + 1 >= clauseEndExclusive)
            return false;

        Token next = tokens[localIndex + 1];
        if (next.Kind != TokenKind.Punctuation ||
            next.Text != "." ||
            !next.HasTrait(TokenTraits.AdjacentToPrevious))
        {
            return false;
        }

        Token token = tokens[localIndex];
        if (token.Text.Length == 1)
            return true;

        PackedUkTag[] tags = GetTags(packedTagsByToken, token.DocumentIndex);
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].IsAbbreviation)
                return true;
        }

        if (_segmentationProfile is not null && HasSignificantTokenAfter(tokens, localIndex + 1))
        {
            string lower = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
            return _segmentationProfile.StructuralAbbreviations.Contains(lower) ||
                   _segmentationProfile.TitleAbbreviations.Contains(lower) ||
                   _segmentationProfile.UnitAbbreviations.Contains(lower);
        }

        return false;
    }

    private static bool HasSignificantTokenAfter(IReadOnlyList<Token> tokens, int dotIndex)
    {
        for (int i = dotIndex + 1; i < tokens.Count; i++)
        {
            if (tokens[i].IsSignificant)
                return true;
        }

        return false;
    }

    private static int FindPreviousWord(IReadOnlyList<Token> tokens, int fromIndex)
    {
        for (int i = fromIndex; i >= 0; i--)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;

            return tokens[i].Kind == TokenKind.Word ? i : -1;
        }

        return -1;
    }

    private static int FindNextWordInClause(IReadOnlyList<Token> tokens, int fromIndex, int endExclusive)
    {
        for (int i = fromIndex; i < endExclusive; i++)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;

            return tokens[i].Kind == TokenKind.Word ? i : -1;
        }

        return -1;
    }

    private static PackedUkTag[] GetTags(PackedUkTag[][] packedByToken, int docIdx) =>
        (uint)docIdx < (uint)packedByToken.Length ? packedByToken[docIdx] ?? [] : [];

    private static bool IsKnown(bool[] knownMask, int docIdx) =>
        (uint)docIdx < (uint)knownMask.Length && knownMask[docIdx];

    private static bool HasPos(PackedUkTag[] tags, PartOfSpeech pos)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].Pos == pos)
                return true;
        }

        return false;
    }

    private static bool HasAnyCase(PackedUkTag[] tags, CaseMask caseMask)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if ((tags[i].Cases & caseMask) != CaseMask.None)
                return true;
        }

        return false;
    }

    private static bool IsStrictlyPos(PackedUkTag[] tags, PartOfSpeech pos)
    {
        if (tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].Pos != pos)
                return false;
        }

        return true;
    }

    private static bool IsStrictlyNominalOrVerbal(PackedUkTag[][] packedByToken, int docIdx)
    {
        PackedUkTag[] tags = GetTags(packedByToken, docIdx);
        if (tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].Pos is not (PartOfSpeech.Noun or PartOfSpeech.Verb or PartOfSpeech.Adjective))
                return false;
        }

        return true;
    }

    private static bool HasNominativeNounTag(PackedUkTag[] tags)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].Pos == PartOfSpeech.Noun && (tags[i].Cases & CaseMask.Nominative) != CaseMask.None)
                return true;
        }

        return false;
    }

    private static bool HasFiniteVerbTag(PackedUkTag[] tags)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].IsFiniteVerb)
                return true;
        }

        return false;
    }

    private readonly record struct NominalTailResult(
        List<int> Modifiers,
        int HeadTokenDocIndex,
        int OovTokenDocIndex,
        int EndLocalIndex,
        bool HasCoordinatedModifiers);
}
