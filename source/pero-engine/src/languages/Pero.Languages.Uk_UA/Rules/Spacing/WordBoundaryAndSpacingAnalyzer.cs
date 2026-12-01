using System.Collections.Frozen;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.SymSpell;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Rules.Spacing;

/// <summary>
/// Pre-spelling analyzer detecting strictly-guarded glued words, CamelCase joins, shifted space boundaries (TYP-D07),
/// split words (exact, bottom-row spacebar bleed TYP-K01, and split+1-edit TYP-H07), prefix stutters &amp; suffix
/// orphans (TYP-M12/M13), spoonerisms (TYP-B12), missing compound hyphens (TYP-D11), closed-class split adverbs
/// (TYP-I20), PDF mid-word hyphenation, mid-sentence tabs (TYP-M09), multiple spaces, and trailing line whitespace,
/// while shielding intentional foreign/Russian prose sentences from spurious Ukrainian boundary splits.
/// </summary>
public sealed class WordBoundaryAndSpacingAnalyzer : BaseSentenceAnalyzer
{
    private static readonly char[] _bottomRowSpaceBleedChars = ['с', 'м', 'и', 'т', 'ь', 'б', 'і'];

    private static readonly FrozenSet<char> _validSingleLetterUkWords =
        new HashSet<char> { 'в', 'у', 'з', 'і', 'й', 'а', 'о', 'я', 'є' }.ToFrozenSet();

    private static readonly FrozenSet<string> _hyphenatedCompoundPrefixes =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "будь", "казна", "хтозна", "бозна", "аби", "віч", "пліч"
        }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> _commonShortUkWords =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "не", "ні", "на", "до", "за", "по", "та", "то", "бо", "чи", "ще", "це", "де", "як", "же", "би",
            "ти", "ми", "ви", "їх", "її", "їм", "от", "ну", "он", "ту", "те", "ті", "ця", "ці", "цю",
            "із", "зі", "об", "од", "усі", "всі", "все", "так", "там", "тут"
        }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, GrammarCase> _strictSingleCasePrepositions =
        new Dictionary<string, GrammarCase>(StringComparer.Ordinal)
        {
            ["при"] = GrammarCase.Locative,
            ["без"] = GrammarCase.Genitive,
            ["для"] = GrammarCase.Genitive,
            ["біля"] = GrammarCase.Genitive,
            ["до"] = GrammarCase.Genitive,
            ["від"] = GrammarCase.Genitive,
            ["після"] = GrammarCase.Genitive,
            ["проти"] = GrammarCase.Genitive,
            ["серед"] = GrammarCase.Genitive,
            ["навколо"] = GrammarCase.Genitive,
            ["щодо"] = GrammarCase.Genitive,
            ["крізь"] = GrammarCase.Accusative,
            ["через"] = GrammarCase.Accusative
        }.ToFrozenDictionary(StringComparer.Ordinal);

    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly FrozenSet<string> _brandExceptions;
    private readonly NgramLanguageModel _ngramModel;
    private readonly VirtualSymSpellEngine<UkMorphologyTag>? _symSpell;
    private readonly RealWordRulesProfile _realWordRules;
    private readonly ArtifactsProfile? _artifactsProfile;

    public WordBoundaryAndSpacingAnalyzer(
        CompositeLexicon<UkMorphologyTag> lexicon,
        FrozenSet<string> brandExceptions,
        NgramLanguageModel? ngramModel = null,
        VirtualSymSpellEngine<UkMorphologyTag>? symSpell = null,
        RealWordRulesProfile? realWordRules = null,
        ArtifactsProfile? artifactsProfile = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(brandExceptions);

        _lexicon = lexicon;
        _brandExceptions = brandExceptions;
        _ngramModel = ngramModel ?? NgramLanguageModel.Empty(LanguageCode.UkUa);
        _symSpell = symSpell;
        _realWordRules = realWordRules ?? RealWordRulesProfile.Empty;
        _artifactsProfile = artifactsProfile;
    }

    public override string Name => "WordBoundaryAndSpacing";
    public override AnalyzerPhase Phase => AnalyzerPhase.PreSpelling;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingGluedWordsId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingCamelCaseId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingShiftedBoundaryId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingSplitWordId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingStutterFragmentId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingPdfHyphenationId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingMultipleSpacesId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingTrailingWhitespaceId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        bool skipUkrainianBoundarySplits = IsRussianProseSentence(tokens);
        int skipUntilIndex = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (i <= skipUntilIndex)
                continue;

            Token token = tokens[i];

            if (collector.IsSpanClaimed(token.Span))
                continue;

            if (token.Kind == TokenKind.Whitespace)
            {
                CheckWhitespaceToken(tokens, i, collector);
                continue;
            }

            if (skipUkrainianBoundarySplits)
                continue;

            int consumed = TryAnalyzeMultiTokenPatterns(tokens, i, collector);
            if (consumed > 0)
            {
                skipUntilIndex = i + consumed - 1;
                continue;
            }

            if (token.Kind == TokenKind.Word)
                TryAnalyzeSingleWord(token, context, collector);
        }
    }

    private bool IsRussianProseSentence(IReadOnlyList<Token> tokens)
    {
        int totalWords = 0;
        int ruSignals = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            totalWords++;
            if (tok.HasTrait(TokenTraits.ContainsRussianOnlyCyrillic) ||
                (_artifactsProfile is not null && _artifactsProfile.RuSentenceGuardWords.Contains(tok.NormalizedText)))
            {
                ruSignals++;
            }
        }

        return (ruSignals >= 3 && (ruSignals * 2) >= totalWords) || (ruSignals >= 2 && totalWords <= 4);
    }

    private void CheckWhitespaceToken(IReadOnlyList<Token> tokens, int index, IDiagnosticCollector collector)
    {
        Token ws = tokens[index];
        bool hasNewLineAfter = index + 1 < tokens.Count && tokens[index + 1].Kind == TokenKind.NewLine;

        if (hasNewLineAfter)
        {
            ReportFixes(
                collector,
                ws,
                UkrainianRuleCatalog.SpacingTrailingWhitespaceId,
                [SuggestedFix.Delete(ws.Span, "fix.delete_whitespace")]);
            return;
        }

        if (ws.Text.Length > 1 && ContainsOnlySpaces(ws.Text))
        {
            ReportReplacement(collector, ws, UkrainianRuleCatalog.SpacingMultipleSpacesId, " ");
            return;
        }

        if (ws.Text.Contains('\t') &&
            index > 0 &&
            index + 1 < tokens.Count &&
            tokens[index - 1].Kind == TokenKind.Word &&
            tokens[index + 1].Kind == TokenKind.Word)
        {
            ReportReplacement(collector, ws, UkrainianRuleCatalog.SpacingMultipleSpacesId, " ");
        }
    }

    private bool TryAnalyzeSingleWord(Token token, IAnalysisContext context, IDiagnosticCollector collector)
    {
        if (TryDetectCamelCase(token, collector))
            return true;

        if (TryDetectGluedWords(token, context, collector))
            return true;

        return false;
    }

    private bool TryDetectCamelCase(Token token, IDiagnosticCollector collector)
    {
        string lookupForm = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
        if (_brandExceptions.Contains(token.Text) ||
            token.Text.Length < 3 ||
            token.HasTrait(TokenTraits.InvertedCase) ||
            _lexicon.Contains(lookupForm.AsSpan()))
        {
            return false;
        }

        string text = token.Text;
        for (int i = 0; i < text.Length - 1; i++)
        {
            if (char.IsLower(text[i]) &&
                char.IsUpper(text[i + 1]) &&
                IsCyrillic(text[i]) &&
                IsCyrillic(text[i + 1]))
            {
                string left = text[..(i + 1)];
                string right = text[(i + 1)..].ToLower(UkrainianLexer.UkCulture);
                string suggestion = $"{left} {right}";

                ReportFixes(
                    collector,
                    token,
                    UkrainianRuleCatalog.SpacingCamelCaseId,
                    [SuggestedFix.Split(token.Span, suggestion, 0.90f)]);
                collector.ClaimSpan(token.Span);
                return true;
            }
        }

        return false;
    }

    private bool TryDetectGluedWords(Token token, IAnalysisContext context, IDiagnosticCollector collector)
    {
        if (token.Text.Length < 6 ||
            token.HasTrait(TokenTraits.InvertedCase) ||
            token.HasTrait(TokenTraits.MixedCase))
        {
            return false;
        }

        string lookupForm = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
        if (HasElongationRun3Plus(lookupForm.AsSpan()))
            return false;

        if (_lexicon.IsKnownWord(
                lookupForm.AsSpan(),
                context.UserLexicon,
                context.Profile.SessionIgnoredWords))
        {
            return false;
        }

        ReadOnlySpan<char> span = lookupForm.AsSpan();

        if (HasKnownSyllableDittographyCollapse(span))
            return false;

        // Defer missing compound hyphens ("простонапросто" -> "просто-напросто", "поукраїнськи" -> "по-українськи") to SpellChecker/Viterbi
        if (HasKnownCompoundHyphenInsertion(span))
            return false;

        if (_symSpell is not null)
        {
            IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> singleFixes = _symSpell.GetCandidates(lookupForm);
            if (singleFixes.Count > 0 && singleFixes[0].EditDistance <= 0.70f && singleFixes[0].Frequency >= 8)
                return false;
        }

        int bestSplit = -1;
        int bestScore = int.MinValue;
        byte bestBi = 0;
        byte bestMinFreq = 0;

        for (int split = 3; split <= span.Length - 3; split++)
        {
            ReadOnlySpan<char> left = span[..split];
            ReadOnlySpan<char> right = span[split..];

            if (!TryGetStandardLexiconFrequency(left, out byte lFreq) ||
                !TryGetStandardLexiconFrequency(right, out byte rFreq))
            {
                continue;
            }

            byte bi = _ngramModel.IsEmpty
                ? (byte)0
                : _ngramModel.GetBigramScore(MurmurHash3.Hash(left), MurmurHash3.Hash(right));

            byte minFreq = Math.Min(lFreq, rFreq);
            int score = (bi * 4) + (minFreq * 3);
            if (score > bestScore)
            {
                bestScore = score;
                bestSplit = split;
                bestBi = bi;
                bestMinFreq = minFreq;
            }
        }

        if (bestSplit < 0)
            return false;

        if (!_ngramModel.IsEmpty && bestBi == 0 && bestMinFreq < 14)
            return false;

        if (_ngramModel.IsEmpty && bestMinFreq < 10)
            return false;

        if (bestBi == 0 && HasBigramSupportedThreeWordSplit(span))
            return false;

        string suggestion = string.Concat(
            token.Text.AsSpan(0, bestSplit),
            " ",
            token.Text.AsSpan(bestSplit));

        ReportFixes(
            collector,
            token,
            UkrainianRuleCatalog.SpacingGluedWordsId,
            [SuggestedFix.Split(token.Span, suggestion, 0.85f)]);
        collector.ClaimSpan(token.Span);
        return true;
    }

    private bool HasKnownSyllableDittographyCollapse(ReadOnlySpan<char> word)
    {
        if (word.Length < 6 || word.Length > 48)
            return false;

        Span<char> buffer = stackalloc char[word.Length];
        for (int k = 2; k <= 4; k++)
        {
            int limit = word.Length - (2 * k);
            for (int i = 0; i <= limit; i++)
            {
                if (!word.Slice(i, k).SequenceEqual(word.Slice(i + k, k)))
                    continue;

                word[..(i + k)].CopyTo(buffer);
                word[(i + (2 * k))..].CopyTo(buffer[(i + k)..]);
                if (TryGetStandardLexiconFrequency(buffer[..(word.Length - k)], out _))
                    return true;
            }
        }

        return false;
    }

    private bool HasKnownCompoundHyphenInsertion(ReadOnlySpan<char> word)
    {
        if (word.Length < 5 || word.Length > 48)
            return false;

        Span<char> buffer = stackalloc char[word.Length + 1];
        for (int k = 2; k <= word.Length - 2; k++)
        {
            word[..k].CopyTo(buffer);
            buffer[k] = '-';
            word[k..].CopyTo(buffer[(k + 1)..]);

            if (_lexicon.TryGetFrequencyAndTags(buffer, out _, out UkMorphologyTag[] tags) && !IsAllBadTags(tags))
                return true;
        }

        return false;
    }

    private bool HasBigramSupportedThreeWordSplit(ReadOnlySpan<char> word)
    {
        if (_ngramModel.IsEmpty || word.Length < 7 || word.Length > 28)
            return false;

        for (int a = 1; a <= word.Length - 3; a++)
        {
            ReadOnlySpan<char> p1 = word[..a];
            if (p1.Length == 1 && !_validSingleLetterUkWords.Contains(p1[0]))
                continue;

            if (!TryGetStandardLexiconFrequency(p1, out byte f1) || f1 < 12)
                continue;

            ulong h1 = MurmurHash3.Hash(p1);
            for (int b = a + 1; b <= word.Length - 1; b++)
            {
                ReadOnlySpan<char> p2 = word[a..b];
                if (p2.Length == 1 && !_validSingleLetterUkWords.Contains(p2[0]))
                    continue;

                ReadOnlySpan<char> p3 = word[b..];
                if (p3.Length == 1 && !_validSingleLetterUkWords.Contains(p3[0]))
                    continue;

                if (!TryGetStandardLexiconFrequency(p2, out byte f2) || f2 < 12 ||
                    !TryGetStandardLexiconFrequency(p3, out byte f3) || f3 < 12)
                {
                    continue;
                }

                ulong h2 = MurmurHash3.Hash(p2);
                ulong h3 = MurmurHash3.Hash(p3);
                if (_ngramModel.GetBigramScore(h1, h2) >= 40 || _ngramModel.GetBigramScore(h2, h3) >= 40)
                    return true;
            }
        }

        return false;
    }

    private int TryAnalyzeMultiTokenPatterns(
        IReadOnlyList<Token> tokens,
        int startIndex,
        IDiagnosticCollector collector)
    {
        if (TryDetectSplitWordOrBoundarySlip(tokens, startIndex, collector))
            return 3;

        int pdfConsumed = TryDetectPdfHyphenation(tokens, startIndex, collector);
        if (pdfConsumed > 0)
            return pdfConsumed;

        return 0;
    }

    private bool TryDetectSplitWordOrBoundarySlip(
        IReadOnlyList<Token> tokens,
        int i,
        IDiagnosticCollector collector)
    {
        if (i + 2 >= tokens.Count)
            return false;

        Token t1 = tokens[i];
        Token t2 = tokens[i + 1];
        Token t3 = tokens[i + 2];

        if (t1.Kind != TokenKind.Word || t3.Kind != TokenKind.Word)
            return false;

        if (t2.Kind != TokenKind.Whitespace || t2.Text != " ")
            return false;

        if (collector.IsSpanClaimed(t3.Span))
            return false;

        string norm1 = UkrainianWordNormalizer.NormalizeForLexicon(t1.NormalizedText);
        string norm3 = UkrainianWordNormalizer.NormalizeForLexicon(t3.NormalizedText);

        bool known1 = TryGetStandardLexiconFrequencyWithTags(norm1.AsSpan(), out byte freq1, out _);
        bool known3 = TryGetStandardLexiconFrequencyWithTags(norm3.AsSpan(), out byte freq3, out UkMorphologyTag[] tags3);

        ulong prevWordHash = ResolvePrecedingWordHash(tokens, i);
        ulong nextWordHash = ResolveFollowingWordHash(tokens, i + 2);

        if (known1 && known3)
        {
            // A1. Closed-class unconditional split adverbs (TYP-I20: "на приклад" -> "наприклад")
            string spacedPair = $"{norm1} {norm3}";
            if (_realWordRules.UnconditionalSplitMerges.TryGetValue(spacedPair, out string? mergedAdverb))
            {
                ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingSplitWordId, MatchCapitalization(mergedAdverb, t1.Text), 0.90f);
                return true;
            }

            // A2. Missing compound hyphen (TYP-D11: "будь який" -> "будь-який")
            if (_hyphenatedCompoundPrefixes.Contains(norm1))
            {
                string hyphenated = $"{norm1}-{norm3}";
                if (TryGetStandardLexiconFrequency(hyphenated.AsSpan(), out _))
                {
                    ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingSplitWordId, MatchCapitalization(hyphenated, t1.Text), 0.90f);
                    return true;
                }
            }

            // A3. Suffix-orphan whose tail happens to be a rare interjection/particle in VESUM ("книги ги" -> "книги", TYP-M13)
            if (norm1.Length >= 4 &&
                norm3.Length is >= 2 and <= 3 &&
                norm1.EndsWith(norm3, StringComparison.Ordinal) &&
                !_commonShortUkWords.Contains(norm3) &&
                (freq3 <= 12 || IsOnlyInterjectionOrOnomatopoeia(tags3)))
            {
                byte pairBi = _ngramModel.IsEmpty
                    ? (byte)0
                    : _ngramModel.GetBigramScore(MurmurHash3.Hash(norm1), MurmurHash3.Hash(norm3));

                byte rightOuterBi = !_ngramModel.IsEmpty && nextWordHash != 0UL
                    ? _ngramModel.GetBigramScore(MurmurHash3.Hash(norm3), nextWordHash)
                    : (byte)0;

                if (pairBi == 0 && rightOuterBi == 0)
                {
                    ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingStutterFragmentId, t1.Text, 0.88f);
                    return true;
                }
            }

            // A4. Accidental mid-word space producing a rare/obscure half or prep-case break ("Веселий при віт друзям" -> "привіт", TYP-D06)
            string combinedKnown = string.Concat(norm1, norm3);
            if (combinedKnown.Length >= 5 &&
                TryGetStandardLexiconFrequency(combinedKnown.AsSpan(), out byte mergedFreq))
            {
                ulong h1 = MurmurHash3.Hash(norm1);
                ulong h3 = MurmurHash3.Hash(norm3);
                ulong hMerged = MurmurHash3.Hash(combinedKnown);
                byte pairBi = _ngramModel.IsEmpty ? (byte)0 : _ngramModel.GetBigramScore(h1, h3);
                byte leftOuterBi = !_ngramModel.IsEmpty && prevWordHash != 0UL ? _ngramModel.GetBigramScore(prevWordHash, h1) : (byte)0;
                byte rightOuterBi = !_ngramModel.IsEmpty && nextWordHash != 0UL ? _ngramModel.GetBigramScore(h3, nextWordHash) : (byte)0;
                byte mergedBiLeft = !_ngramModel.IsEmpty && prevWordHash != 0UL ? _ngramModel.GetBigramScore(prevWordHash, hMerged) : (byte)0;
                byte mergedBiRight = !_ngramModel.IsEmpty && nextWordHash != 0UL ? _ngramModel.GetBigramScore(hMerged, nextWordHash) : (byte)0;
                byte minHalfFreq = Math.Min(freq1, freq3);

                bool isRareCollision =
                    (minHalfFreq <= 6 && mergedFreq >= 9) ||
                    (minHalfFreq <= 11 && mergedFreq >= minHalfFreq + 3 && leftOuterBi == 0 && rightOuterBi == 0) ||
                    (minHalfFreq <= 14 && mergedFreq >= minHalfFreq && leftOuterBi == 0 && rightOuterBi == 0 &&
                     (mergedBiLeft >= 20 || mergedBiRight >= 20)) ||
                    (minHalfFreq <= 14 && mergedFreq >= minHalfFreq && rightOuterBi == 0 &&
                     !t3.HasTrait(TokenTraits.StartsUpper) && IsStrictPrepositionCaseMismatch(norm1, tags3));

                if (pairBi == 0 && isRareCollision)
                {
                    ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingSplitWordId, MatchCapitalization(combinedKnown, t1.Text), 0.88f);
                    return true;
                }
            }

            return false;
        }

        // Lookahead Protection: if t3 is OOV and forms an exact split, stutter, or boundary slip with t5, advance cleanly to t3!
        if (!known3 && ShouldDeferToNextWordPair(tokens, i + 2, norm3))
            return false;

        string combined = string.Concat(norm1, norm3);
        byte exactMergeFreq = 0;
        bool hasExactMerge = combined.Length >= 4 && TryGetStandardLexiconFrequency(combined.AsSpan(), out exactMergeFreq);
        bool hasShiftedBoundary = TryFindBestShiftedSpaceBoundary(
            t1,
            t3,
            norm1,
            norm3,
            known1,
            known3,
            prevWordHash,
            nextWordHash,
            out string? shiftedPhrase,
            out int shiftedScore);

        if (hasExactMerge && hasShiftedBoundary)
        {
            int exactMergeScore = ScoreSingleWordInContext(combined, exactMergeFreq, prevWordHash, nextWordHash);
            if (shiftedScore > exactMergeScore + 150)
            {
                ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingShiftedBoundaryId, shiftedPhrase!, 0.91f);
                return true;
            }

            ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingSplitWordId, MatchCapitalization(combined, t1.Text), 0.90f);
            return true;
        }

        if (hasExactMerge)
        {
            ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingSplitWordId, MatchCapitalization(combined, t1.Text), 0.90f);
            return true;
        }

        // Case C: Prefix-Stutter ("прив привіт" -> "привіт", TYP-M12) and Suffix-Orphan ("книги ги" -> "книги", TYP-M13)
        if (!known1 && known3 && norm1.Length >= 2 && norm3.StartsWith(norm1, StringComparison.Ordinal))
        {
            ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingStutterFragmentId, MatchCapitalization(t3.Text, t1.Text), 0.92f);
            return true;
        }

        if (known1 && !known3 && norm1.Length >= 4 && norm3.Length <= 3 && norm1.EndsWith(norm3, StringComparison.Ordinal))
        {
            ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingStutterFragmentId, t1.Text, 0.90f);
            return true;
        }

        // Case D: Shifted Space Boundary ("вм істі" -> "в місті", "варіянтомй ого" -> "варіянтом його", TYP-D07)
        if (hasShiftedBoundary)
        {
            ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingShiftedBoundaryId, shiftedPhrase!, 0.91f);
            return true;
        }

        // Case E: Bottom-Row Spacebar Bleed ("докумен и" -> "документи", "зві но" -> "звісно", "См чок" -> "Смичок", TYP-K01)
        if (TryDetectBottomRowSpacebarBleed(t1, t2, t3, norm1, norm3, known1, known3, freq1, freq3, prevWordHash, nextWordHash, collector))
            return true;

        // Case F: Cross-Boundary Spoonerism ("пвіт сривіт" -> "світ привіт", TYP-B12)
        if (!known1 && !known3 && norm1.Length >= 3 && norm3.Length >= 3)
        {
            string swap1 = string.Concat(norm3.AsSpan(0, 1), norm1.AsSpan(1));
            string swap2 = string.Concat(norm1.AsSpan(0, 1), norm3.AsSpan(1));
            if (TryGetStandardLexiconFrequency(swap1.AsSpan(), out _) &&
                TryGetStandardLexiconFrequency(swap2.AsSpan(), out _))
            {
                string suggestion = $"{MatchCapitalization(swap1, t1.Text)} {swap2}";
                ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingShiftedBoundaryId, suggestion, 0.88f);
                return true;
            }
        }

        // Case G: Split Word + 1-Edit Typo ("пр віт" -> "привіт", TYP-H07), strictly guarded against swallowing valid words ("судо і")
        if (_symSpell is not null &&
            combined.Length >= 5 &&
            (!known1 && !known3 || (Math.Min(freq1, freq3) <= 6 && (known1 ? freq1 : freq3) < 16)))
        {
            IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> mergedFixes = _symSpell.GetCandidates(combined);
            if (mergedFixes.Count > 0 && mergedFixes[0].EditDistance <= 0.60f && mergedFixes[0].Frequency >= 10)
            {
                ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingSplitWordId, MatchCapitalization(mergedFixes[0].Word, t1.Text), 0.85f);
                return true;
            }
        }

        return false;
    }

    private static bool IsStrictPrepositionCaseMismatch(string prepNormalized, UkMorphologyTag[] rightTags)
    {
        if (rightTags.Length == 0 || !_strictSingleCasePrepositions.TryGetValue(prepNormalized, out GrammarCase requiredCase))
            return false;

        for (int i = 0; i < rightTags.Length; i++)
        {
            UkMorphologyTag tag = rightTags[i];
            if (tag.PartOfSpeech != PartOfSpeech.Noun)
                return false;

            if (tag.Case == requiredCase || tag.Case is GrammarCase.Uninflected or GrammarCase.None)
                return false;
        }

        return true;
    }

    private bool ShouldDeferToNextWordPair(IReadOnlyList<Token> tokens, int idx3, string norm3)
    {
        if (idx3 + 2 >= tokens.Count)
            return false;

        if (tokens[idx3 + 1].Kind != TokenKind.Whitespace ||
            tokens[idx3 + 1].Text != " " ||
            tokens[idx3 + 2].Kind != TokenKind.Word)
        {
            return false;
        }

        string norm5 = UkrainianWordNormalizer.NormalizeForLexicon(tokens[idx3 + 2].NormalizedText);
        bool known5 = TryGetStandardLexiconFrequency(norm5.AsSpan(), out _);

        // Prefix stutter ("Чи реа реалізуються" -> defer to "реа реалізуються")
        if (known5 && norm3.Length >= 2 && norm5.StartsWith(norm3, StringComparison.Ordinal))
            return true;

        if (known5)
            return false;

        // Exact split ("в дру гому" -> defer to "другому")
        string nextCombined = string.Concat(norm3, norm5);
        if (nextCombined.Length >= 4 && TryGetStandardLexiconFrequency(nextCombined.AsSpan(), out _))
            return true;

        return false;
    }

    private bool TryFindBestShiftedSpaceBoundary(
        Token t1,
        Token t3,
        string norm1,
        string norm3,
        bool known1,
        bool known3,
        ulong prevWordHash,
        ulong nextWordHash,
        out string? bestPhrase,
        out int bestScore)
    {
        bestPhrase = null;
        bestScore = int.MinValue;

        int competingSingleWordScore = ComputeCompetingSingleWordRepairScore(
            norm1,
            norm3,
            known1,
            known3,
            prevWordHash,
            nextWordHash,
            requirePairBigram: true);

        if (norm1.Length >= 2)
        {
            string left = norm1[..^1];
            string right = string.Concat(norm1.AsSpan(norm1.Length - 1, 1), norm3);
            if (IsValidShiftedPair(left, right, known1, known3, norm1.Length, norm3.Length, prevWordHash, nextWordHash, out int score) &&
                score > competingSingleWordScore &&
                score > bestScore)
            {
                bestScore = score;
                bestPhrase = $"{MatchCapitalization(left, t1.Text)} {right}";
            }
        }

        if (norm3.Length >= 2)
        {
            string left = string.Concat(norm1, norm3.AsSpan(0, 1));
            string right = norm3[1..];
            if (IsValidShiftedPair(left, right, known1, known3, norm1.Length, norm3.Length, prevWordHash, nextWordHash, out int score) &&
                score > competingSingleWordScore &&
                score > bestScore)
            {
                bestScore = score;
                bestPhrase = $"{MatchCapitalization(left, t1.Text)} {right}";
            }
        }

        return bestPhrase is not null;
    }

    private int ComputeCompetingSingleWordRepairScore(
        string norm1,
        string norm3,
        bool known1,
        bool known3,
        ulong prevWordHash,
        ulong nextWordHash,
        bool requirePairBigram)
    {
        if (_symSpell is null || known1 == known3)
            return int.MinValue;

        string oov = known1 ? norm3 : norm1;
        string known = known1 ? norm1 : norm3;

        IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> fixes = _symSpell.GetCandidates(oov);
        if (fixes.Count == 0 || fixes[0].EditDistance > 0.65f || fixes[0].Frequency < 8)
            return int.MinValue;

        string left = known1 ? known : fixes[0].Word;
        string right = known1 ? fixes[0].Word : known;

        if (!TryGetStandardLexiconFrequency(left.AsSpan(), out byte lFreq) ||
            !TryGetStandardLexiconFrequency(right.AsSpan(), out byte rFreq))
        {
            return int.MinValue;
        }

        byte pairBi = _ngramModel.IsEmpty
            ? (byte)0
            : _ngramModel.GetBigramScore(MurmurHash3.Hash(left), MurmurHash3.Hash(right));

        if (requirePairBigram && !_ngramModel.IsEmpty && pairBi == 0)
            return int.MinValue;

        return ScoreWordPairInContext(left, right, lFreq, rFreq, prevWordHash, nextWordHash) + (pairBi > 0 ? 80 : 0);
    }

    private bool IsValidShiftedPair(
        string left,
        string right,
        bool origKnown1,
        bool origKnown3,
        int origLeftLen,
        int origRightLen,
        ulong prevWordHash,
        ulong nextWordHash,
        out int score)
    {
        score = 0;

        if ((left.Length == 1 && !_validSingleLetterUkWords.Contains(left[0])) ||
            (right.Length == 1 && !_validSingleLetterUkWords.Contains(right[0])))
        {
            return false;
        }

        if (!TryGetStandardLexiconFrequency(left.AsSpan(), out byte lFreq) ||
            !TryGetStandardLexiconFrequency(right.AsSpan(), out byte rFreq))
        {
            return false;
        }

        ulong lHash = MurmurHash3.Hash(left);
        ulong rHash = MurmurHash3.Hash(right);
        byte internalBi = _ngramModel.IsEmpty ? (byte)0 : _ngramModel.GetBigramScore(lHash, rHash);
        byte leftOuterBi = !_ngramModel.IsEmpty && prevWordHash != 0UL ? _ngramModel.GetBigramScore(prevWordHash, lHash) : (byte)0;
        byte rightOuterBi = !_ngramModel.IsEmpty && nextWordHash != 0UL ? _ngramModel.GetBigramScore(rHash, nextWordHash) : (byte)0;

        if ((left.Length <= 3 && lFreq < 10 && internalBi < 40) ||
            (right.Length <= 3 && rFreq < 10 && internalBi < 40))
        {
            return false;
        }

        byte minFreq = Math.Min(lFreq, rFreq);
        bool bothOrigOov = !origKnown1 && !origKnown3;

        // Recover cases like "варіянтомй ого" -> "варіянтом його" where rare up92 word meets short collision ("ого")
        bool longOovPlusHighFreqGain = !origKnown1 && origLeftLen >= 6 && origRightLen <= 3 && right.Length >= 4 && rFreq >= 20 && lFreq >= 1;
        bool highFreqLeftPlusLongRightGain = !origKnown3 && origRightLen >= 6 && origLeftLen <= 3 && left.Length >= 4 && lFreq >= 20 && rFreq >= 1;

        if (!_ngramModel.IsEmpty)
        {
            bool hasStrongContext = internalBi > 0 ||
                                    longOovPlusHighFreqGain ||
                                    highFreqLeftPlusLongRightGain ||
                                    (bothOrigOov && (leftOuterBi >= 30 || rightOuterBi >= 30 || minFreq >= 10));
            if (!hasStrongContext)
                return false;

            if (!bothOrigOov && !longOovPlusHighFreqGain && !highFreqLeftPlusLongRightGain && minFreq < 8 && internalBi < 40)
                return false;
        }
        else if (minFreq < 10 && !longOovPlusHighFreqGain && !highFreqLeftPlusLongRightGain)
        {
            return false;
        }

        score = ScoreWordPairInContext(left, right, lFreq, rFreq, prevWordHash, nextWordHash);
        return true;
    }

    private int ScoreWordPairInContext(
        string left,
        string right,
        byte lFreq,
        byte rFreq,
        ulong prevWordHash,
        ulong nextWordHash)
    {
        int score = Math.Min(lFreq, rFreq) * 4;
        if (_ngramModel.IsEmpty)
            return score;

        ulong lHash = MurmurHash3.Hash(left);
        ulong rHash = MurmurHash3.Hash(right);

        score += _ngramModel.GetBigramScore(lHash, rHash) * 5;
        if (prevWordHash != 0UL)
        {
            score += _ngramModel.GetBigramScore(prevWordHash, lHash) * 3;
            score += _ngramModel.GetTrigramScore(prevWordHash, lHash, rHash) * 4;
        }

        if (nextWordHash != 0UL)
        {
            score += _ngramModel.GetBigramScore(rHash, nextWordHash) * 3;
            score += _ngramModel.GetTrigramScore(lHash, rHash, nextWordHash) * 4;
        }

        return score;
    }

    private int ScoreSingleWordInContext(string word, byte freq, ulong prevWordHash, ulong nextWordHash)
    {
        int score = freq * 4;
        if (_ngramModel.IsEmpty)
            return score;

        ulong h = MurmurHash3.Hash(word);
        if (prevWordHash != 0UL)
            score += _ngramModel.GetBigramScore(prevWordHash, h) * 4;
        if (nextWordHash != 0UL)
            score += _ngramModel.GetBigramScore(h, nextWordHash) * 4;
        if (prevWordHash != 0UL && nextWordHash != 0UL)
            score += _ngramModel.GetTrigramScore(prevWordHash, h, nextWordHash) * 5;

        return score;
    }

    private bool TryDetectBottomRowSpacebarBleed(
        Token t1,
        Token t2,
        Token t3,
        string norm1,
        string norm3,
        bool known1,
        bool known3,
        byte freq1,
        byte freq3,
        ulong prevWordHash,
        ulong nextWordHash,
        IDiagnosticCollector collector)
    {
        int totalLen = norm1.Length + 1 + norm3.Length;
        if (totalLen < 4 || totalLen > 48)
            return false;

        Span<char> buffer = stackalloc char[totalLen];
        norm1.AsSpan().CopyTo(buffer);
        norm3.AsSpan().CopyTo(buffer[(norm1.Length + 1)..]);

        string? bestWord = null;
        byte bestFreq = 0;
        int bestScore = int.MinValue;

        for (int c = 0; c < _bottomRowSpaceBleedChars.Length; c++)
        {
            buffer[norm1.Length] = _bottomRowSpaceBleedChars[c];
            if (!TryGetStandardLexiconFrequency(buffer, out byte freq))
                continue;

            string cand = buffer.ToString();
            int score = ScoreSingleWordInContext(cand, freq, prevWordHash, nextWordHash);
            if (bestWord is null || score > bestScore)
            {
                bestWord = cand;
                bestFreq = freq;
                bestScore = score;
            }
        }

        if (bestWord is null)
            return false;

        if (known1 != known3)
        {
            byte validFreq = known1 ? freq1 : freq3;
            int competingScore = ComputeCompetingSingleWordRepairScore(
                norm1,
                norm3,
                known1,
                known3,
                prevWordHash,
                nextWordHash,
                requirePairBigram: true);

            if (competingScore > int.MinValue && bestScore <= competingScore)
                return false;

            if (competingScore > int.MinValue && validFreq >= 18 && bestFreq < 10 && bestScore < 60)
                return false;
        }
        else if (bestFreq < 6 && bestScore < 40)
        {
            return false;
        }

        ReportMerge(collector, [t1, t2, t3], UkrainianRuleCatalog.SpacingSplitWordId, MatchCapitalization(bestWord, t1.Text), 0.89f);
        return true;
    }

    private int TryDetectPdfHyphenation(
        IReadOnlyList<Token> tokens,
        int i,
        IDiagnosticCollector collector)
    {
        if (i + 3 >= tokens.Count)
            return 0;

        Token t1 = tokens[i];
        Token t2 = tokens[i + 1];

        if (t1.Kind != TokenKind.Word || t2.Kind != TokenKind.Punctuation || t2.Text is not ("-" or "—"))
            return 0;

        int nextIdx = i + 2;
        if (nextIdx < tokens.Count && tokens[nextIdx].Kind == TokenKind.Whitespace)
            nextIdx++;

        if (nextIdx + 1 >= tokens.Count || tokens[nextIdx].Kind != TokenKind.NewLine)
            return 0;

        int word2Idx = nextIdx + 1;
        if (tokens[word2Idx].Kind == TokenKind.Whitespace)
            word2Idx++;

        if (word2Idx >= tokens.Count || tokens[word2Idx].Kind != TokenKind.Word)
            return 0;

        Token tWord2 = tokens[word2Idx];
        string norm1 = UkrainianWordNormalizer.NormalizeForLexicon(t1.NormalizedText);
        string norm2 = UkrainianWordNormalizer.NormalizeForLexicon(tWord2.NormalizedText);
        string combined = string.Concat(norm1, norm2);
        if (!TryGetStandardLexiconFrequency(combined.AsSpan(), out _))
            return 0;

        int consumed = word2Idx - i + 1;
        var chunk = new Token[consumed];
        for (int k = 0; k < consumed; k++)
            chunk[k] = tokens[i + k];

        ReportMerge(collector, chunk, UkrainianRuleCatalog.SpacingPdfHyphenationId, MatchCapitalization(combined, t1.Text), 0.95f);
        return consumed;
    }

    private bool TryGetStandardLexiconFrequency(ReadOnlySpan<char> word, out byte frequency) =>
        TryGetStandardLexiconFrequencyWithTags(word, out frequency, out _);

    private bool TryGetStandardLexiconFrequencyWithTags(ReadOnlySpan<char> word, out byte frequency, out UkMorphologyTag[] tags)
    {
        frequency = 0;
        if (!_lexicon.TryGetFrequencyAndTags(word, out byte freq, out tags))
            return false;

        if (IsAllBadOrSubstandard(tags))
            return false;

        frequency = freq;
        return true;
    }

    private static bool IsAllBadTags(UkMorphologyTag[] tags)
    {
        if (tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if ((tags[i].Features & (GrammarFeatures.Bad | GrammarFeatures.Vulgar | GrammarFeatures.Obscene)) == 0)
                return false;
        }

        return true;
    }

    private static bool IsAllBadOrSubstandard(UkMorphologyTag[] tags)
    {
        if (tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if ((tags[i].Features & (GrammarFeatures.Bad | GrammarFeatures.Substandard)) == 0)
                return false;
        }

        return true;
    }

    private static bool IsOnlyInterjectionOrOnomatopoeia(UkMorphologyTag[] tags)
    {
        if (tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].PartOfSpeech is not (PartOfSpeech.Interjection or PartOfSpeech.Onomatopoeia))
                return false;
        }

        return true;
    }

    private static ulong ResolvePrecedingWordHash(IReadOnlyList<Token> tokens, int idx)
    {
        for (int k = idx - 1; k >= 0; k--)
        {
            if (tokens[k].IsWhitespaceOrNewLine)
                continue;

            return tokens[k].Kind == TokenKind.Word
                ? MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(tokens[k].NormalizedText))
                : 0UL;
        }

        return 0UL;
    }

    private static ulong ResolveFollowingWordHash(IReadOnlyList<Token> tokens, int idx)
    {
        for (int k = idx + 1; k < tokens.Count; k++)
        {
            if (tokens[k].IsWhitespaceOrNewLine)
                continue;

            return tokens[k].Kind == TokenKind.Word
                ? MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(tokens[k].NormalizedText))
                : 0UL;
        }

        return 0UL;
    }

    private void ReportMerge(
        IDiagnosticCollector collector,
        Token[] chunk,
        RuleId ruleId,
        string replacement,
        float confidence)
    {
        var span = TextSpan.FromBounds(chunk[0].Span.Start, chunk[^1].Span.End);
        ReportFixes(collector, chunk, ruleId, [SuggestedFix.Merge(span, replacement, confidence)], confidence: confidence);
        collector.ClaimSpan(span);
    }

    private static bool HasElongationRun3Plus(ReadOnlySpan<char> word)
    {
        int run = 1;
        for (int i = 1; i < word.Length; i++)
        {
            if (word[i] == word[i - 1])
            {
                if (++run >= 3)
                    return true;
            }
            else
            {
                run = 1;
            }
        }

        return false;
    }

    private static bool ContainsOnlySpaces(string text)
    {
        foreach (char c in text)
        {
            if (c != ' ')
                return false;
        }

        return true;
    }

    private static bool IsCyrillic(char c) =>
        c is (>= '\u0400' and <= '\u04FF') or (>= '\u0500' and <= '\u052F');

    private static string MatchCapitalization(string suggestion, string originalReference)
    {
        if (string.IsNullOrEmpty(originalReference) || string.IsNullOrEmpty(suggestion))
            return suggestion;

        return char.IsUpper(originalReference[0])
            ? char.ToUpper(suggestion[0], UkrainianLexer.UkCulture) + suggestion[1..]
            : suggestion;
    }
}
