using Pero.Core.Document;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Punctuation;

/// <summary>
/// Pass 4: Linear-time O(N) Homogeneous Series Detector (§ 158.I.1–6, § 160.I, § 161.I.5).
/// Identifies chains of &gt;= 2 coordinated syntactic items sharing compatible grammatical roles,
/// along with preceding/following generalizing words and repeated conjunction patterns.
/// </summary>
internal sealed class HomogeneousSeriesDetector
{
    public List<HomogeneousSeries> DetectSeries(
        Sentence sentence,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        PackedUkTag[][] packedByToken)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count == 0)
            return [];

        var results = new List<HomogeneousSeries>(2);
        var visitedStarts = new HashSet<int>();

        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != TokenKind.Word || visitedStarts.Contains(i))
                continue;

            int docIdx = tokens[i].DocumentIndex;
            TokenDelimiterContext delimCtx = GetDelimiterContext(delimiterContextsByToken, docIdx);
            if (delimCtx.IsProtectedAtom)
                continue;

            PunctuationTokenFlags flags = GetFlags(flagsByToken, docIdx);
            if ((flags & PunctuationTokenFlags.IsOovToken) != 0)
                continue;

            if ((flags & PunctuationTokenFlags.IsGeneralizingWord) != 0 &&
                TryBuildSeriesAfterGeneralizing(sentence, tokens, i, delimCtx.NestingDepth, flagsByToken, delimiterContextsByToken, packedByToken, out HomogeneousSeries genSeries, out int genEnd))
            {
                results.Add(genSeries);
                MarkVisited(visitedStarts, genSeries);
                i = genEnd;
                continue;
            }

            if (TryBuildCoordinatedSeries(sentence, tokens, i, delimCtx.NestingDepth, flagsByToken, delimiterContextsByToken, packedByToken, out HomogeneousSeries coordSeries, out int coordEnd))
            {
                results.Add(coordSeries);
                MarkVisited(visitedStarts, coordSeries);
                i = coordEnd;
            }
        }

        return results;
    }

    private static bool TryBuildSeriesAfterGeneralizing(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int genIdx,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        PackedUkTag[][] packedByToken,
        out HomogeneousSeries series,
        out int endLocal)
    {
        series = default;
        endLocal = genIdx;

        int searchStart = FindSeriesStartAfterGeneralizing(tokens, genIdx, baseDepth, flagsByToken, delimiterContextsByToken);
        if (searchStart < 0)
            return false;

        if (!TryScanChain(tokens, searchStart, baseDepth, flagsByToken, delimiterContextsByToken, packedByToken,
                out List<int> starts, out List<int> ends, out bool hasRepeated, out string? repText))
        {
            return false;
        }

        endLocal = ends[^1];
        series = new HomogeneousSeries(
            sentence.SentenceIndex,
            starts,
            ends,
            GeneralizingWordLocalIndex: genIdx,
            GeneralizingWordPrecedes: true,
            HasRepeatedConjunction: hasRepeated,
            RepeatedConjunctionText: repText);
        return true;
    }

    private static bool TryBuildCoordinatedSeries(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int startIdx,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        PackedUkTag[][] packedByToken,
        out HomogeneousSeries series,
        out int endLocal)
    {
        series = default;
        endLocal = startIdx;

        if (!TryScanChain(tokens, startIdx, baseDepth, flagsByToken, delimiterContextsByToken, packedByToken,
                out List<int> starts, out List<int> ends, out bool hasRepeated, out string? repText))
        {
            return false;
        }

        int genAfter = FindTrailingGeneralizingWord(tokens, ends[^1] + 1, baseDepth, flagsByToken, delimiterContextsByToken);
        endLocal = genAfter >= 0 ? genAfter : ends[^1];

        series = new HomogeneousSeries(
            sentence.SentenceIndex,
            starts,
            ends,
            GeneralizingWordLocalIndex: genAfter,
            GeneralizingWordPrecedes: false,
            HasRepeatedConjunction: hasRepeated,
            RepeatedConjunctionText: repText);
        return true;
    }

    private static bool TryScanChain(
        IReadOnlyList<Token> tokens,
        int firstWordIdx,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        PackedUkTag[][] packedByToken,
        out List<int> starts,
        out List<int> ends,
        out bool hasRepeated,
        out string? repeatedText)
    {
        starts = [];
        ends = [];
        hasRepeated = false;
        repeatedText = null;

        int firstDoc = tokens[firstWordIdx].DocumentIndex;
        if ((uint)firstDoc >= (uint)packedByToken.Length || packedByToken[firstDoc].Length == 0)
            return false;

        PunctuationTokenFlags firstFlags = GetFlags(flagsByToken, firstDoc);
        if ((firstFlags & (PunctuationTokenFlags.IsCoordinatingCopulative | PunctuationTokenFlags.IsCoordinatingDisjunctive |
                           PunctuationTokenFlags.IsCoordinatingAdversative | PunctuationTokenFlags.IsSubordinatingConjunction |
                           PunctuationTokenFlags.InsideNonCommaIdiom)) != 0)
        {
            return false;
        }

        starts.Add(firstWordIdx);
        ends.Add(firstWordIdx);

        string? activeConj = null;
        int conjCount = 0;
        int cursor = firstWordIdx + 1;

        while (cursor < tokens.Count)
        {
            int sepResult = ConsumeSeparator(tokens, cursor, baseDepth, flagsByToken, delimiterContextsByToken, out string? conjText, out int nextWordIdx);
            if (sepResult <= 0 || nextWordIdx < 0)
                break;

            if (conjText is not null)
            {
                if (activeConj is null)
                    activeConj = conjText;
                if (string.Equals(activeConj, conjText, StringComparison.Ordinal))
                    conjCount++;
            }

            if (!AreCompatibleSeriesMembers(tokens[firstWordIdx], tokens[nextWordIdx], flagsByToken, packedByToken))
                break;

            starts.Add(nextWordIdx);
            ends.Add(nextWordIdx);
            cursor = nextWordIdx + 1;
        }

        if (starts.Count < 2)
            return false;

        hasRepeated = conjCount >= 2 && activeConj is not null;
        repeatedText = hasRepeated ? activeConj : null;
        return true;
    }

    private static int ConsumeSeparator(
        IReadOnlyList<Token> tokens,
        int from,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        out string? conjText,
        out int nextWordIdx)
    {
        conjText = null;
        nextWordIdx = -1;
        bool sawDelimiter = false;

        for (int i = from; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;

            if (GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth != baseDepth)
                return 0;

            if (tok.Kind == TokenKind.Punctuation)
            {
                if (tok.Text is "," or ";" && !sawDelimiter)
                {
                    sawDelimiter = true;
                    continue;
                }

                return 0;
            }

            if (tok.Kind != TokenKind.Word)
                return 0;

            PunctuationTokenFlags f = GetFlags(flagsByToken, tok.DocumentIndex);
            if ((f & (PunctuationTokenFlags.IsCoordinatingCopulative | PunctuationTokenFlags.IsCoordinatingDisjunctive)) != 0)
            {
                if (conjText is not null)
                    return 0;

                conjText = tok.NormalizedText;
                sawDelimiter = true;
                continue;
            }

            if (!sawDelimiter)
                return 0;

            nextWordIdx = i;
            return 1;
        }

        return 0;
    }

    private static bool AreCompatibleSeriesMembers(
        Token anchor,
        Token candidate,
        PunctuationTokenFlags[] flagsByToken,
        PackedUkTag[][] packedByToken)
    {
        int aDoc = anchor.DocumentIndex;
        int cDoc = candidate.DocumentIndex;

        if ((GetFlags(flagsByToken, cDoc) & PunctuationTokenFlags.InsideNonCommaIdiom) != 0)
            return false;

        if ((uint)aDoc >= (uint)packedByToken.Length || (uint)cDoc >= (uint)packedByToken.Length)
            return false;

        PackedUkTag[] aTags = packedByToken[aDoc];
        PackedUkTag[] cTags = packedByToken[cDoc];

        for (int i = 0; i < aTags.Length; i++)
        {
            for (int j = 0; j < cTags.Length; j++)
            {
                if (TagsShareHomogeneousRole(aTags[i], cTags[j]))
                    return true;
            }
        }

        return false;
    }

    private static bool TagsShareHomogeneousRole(PackedUkTag a, PackedUkTag b)
    {
        if (a.Pos != b.Pos)
            return false;

        return a.Pos switch
        {
            PartOfSpeech.Noun or PartOfSpeech.Pronoun or PartOfSpeech.Numeral => (a.Cases & b.Cases) != CaseMask.None,
            PartOfSpeech.Adjective => (a.Cases & b.Cases) != CaseMask.None && (a.Number & b.Number) != NumberMask.None,
            PartOfSpeech.Verb => (a.Tense & b.Tense) != TenseMask.None || (a.Tense == TenseMask.None && b.Tense == TenseMask.None),
            PartOfSpeech.Adverb => true,
            _ => false
        };
    }

    private static int FindSeriesStartAfterGeneralizing(
        IReadOnlyList<Token> tokens,
        int genIdx,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        for (int i = genIdx + 1; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;
            if (GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth != baseDepth)
                return -1;
            if (tok.Kind == TokenKind.Punctuation && tok.Text is ":" or "—" or ",")
                continue;
            if (tok.Kind == TokenKind.Word &&
                (GetFlags(flagsByToken, tok.DocumentIndex) & PunctuationTokenFlags.IsExplanatoryMarker) != 0)
            {
                continue;
            }

            return tok.Kind == TokenKind.Word ? i : -1;
        }

        return -1;
    }

    private static int FindTrailingGeneralizingWord(
        IReadOnlyList<Token> tokens,
        int from,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        for (int i = from; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;
            if (GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth != baseDepth)
                return -1;
            if (tok.Kind == TokenKind.Punctuation && tok.Text is "—" or "," or ":")
                continue;

            return tok.Kind == TokenKind.Word &&
                   (GetFlags(flagsByToken, tok.DocumentIndex) & PunctuationTokenFlags.IsGeneralizingWord) != 0
                ? i
                : -1;
        }

        return -1;
    }

    private static void MarkVisited(HashSet<int> visited, HomogeneousSeries series)
    {
        for (int i = 0; i < series.MemberStartLocalIndices.Count; i++)
            visited.Add(series.MemberStartLocalIndices[i]);
    }

    private static PunctuationTokenFlags GetFlags(PunctuationTokenFlags[] flagsByToken, int docIdx) =>
        (uint)docIdx < (uint)flagsByToken.Length ? flagsByToken[docIdx] : PunctuationTokenFlags.None;

    private static TokenDelimiterContext GetDelimiterContext(TokenDelimiterContext[] contextsByToken, int docIdx) =>
        (uint)docIdx < (uint)contextsByToken.Length ? contextsByToken[docIdx] : default;
}
