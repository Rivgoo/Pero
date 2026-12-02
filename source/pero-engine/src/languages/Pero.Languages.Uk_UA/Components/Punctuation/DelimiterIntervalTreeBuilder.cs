using Pero.Core.Document;

namespace Pero.Languages.Uk_UA.Components.Punctuation;

/// <summary>
/// Pass 1: Linear-time O(N) Delimiter &amp; Quote Interval Tree builder with paragraph-level
/// fallback, ProtectedEntity masking, reversed/mixed quote handling, and § 168 rubrication immunity.
/// </summary>
internal static class DelimiterIntervalTreeBuilder
{
    public static List<DelimiterPairSpan> BuildParagraphDelimiterIntervalTree(
        IReadOnlyList<Token> tokens,
        int paragraphIndex,
        IReadOnlyList<Sentence> sentences,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<DelimiterPairSpan>[] sentenceDelimiterTrees,
        IProtectedSpanLayer? protectedLayer)
    {
        if (tokens.Count == 0)
        {
            for (int s = 0; s < sentences.Count; s++)
                sentenceDelimiterTrees[sentences[s].SentenceIndex] = [];

            return [];
        }

        var openStack = new List<OpenDelimiterFrame>(8);
        var rawPairs = new List<DelimiterPairSpan>(4);
        HashSet<int>? consumedDocIndices = null;
        int balancedCount = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            int docIdx = tok.DocumentIndex;

            if (consumedDocIndices is not null && consumedDocIndices.Contains(docIdx))
                continue;

            if (IsProtectedToken(tok, protectedLayer))
            {
                if ((uint)docIdx < (uint)flagsByToken.Length)
                    flagsByToken[docIdx] |= PunctuationTokenFlags.IsInsideProtectedEntity;

                continue;
            }

            if (tok.Kind is not (TokenKind.Punctuation or TokenKind.Symbol) || tok.Text.Length != 1)
                continue;

            char c = tok.Text[0];
            if (tok.Kind == TokenKind.Symbol && c is not ('<' or '>'))
                continue;

            ProcessDelimiterChar(
                tokens,
                i,
                paragraphIndex,
                tok,
                c,
                openStack,
                rawPairs,
                flagsByToken,
                ref consumedDocIndices,
                ref balancedCount);
        }

        DrainRemainingOpeners(paragraphIndex, openStack, rawPairs);

        if (rawPairs.Count == 0)
        {
            AssignZeroDelimiterContexts(tokens, delimiterContextsByToken, protectedLayer);
            for (int s = 0; s < sentences.Count; s++)
                sentenceDelimiterTrees[sentences[s].SentenceIndex] = [];

            return [];
        }

        var balancedPairs = new List<DelimiterPairSpan>(balancedCount);
        var unbalancedPairs = new List<DelimiterPairSpan>(rawPairs.Count - balancedCount);

        for (int i = 0; i < rawPairs.Count; i++)
        {
            if (rawPairs[i].IsBalanced)
                balancedPairs.Add(rawPairs[i]);
            else
                unbalancedPairs.Add(rawPairs[i]);
        }

        balancedPairs.Sort(static (a, b) =>
        {
            int openCmp = a.OpenTokenDocIndex.CompareTo(b.OpenTokenDocIndex);
            return openCmp != 0 ? openCmp : b.CloseTokenDocIndex.CompareTo(a.CloseTokenDocIndex);
        });

        int[] tokenEnclosingBalancedIndex = new int[tokens.Count];
        Array.Fill(tokenEnclosingBalancedIndex, -1);

        AssignTokenContextsAndNestingDepths(
            tokens,
            balancedPairs,
            flagsByToken,
            delimiterContextsByToken,
            tokenEnclosingBalancedIndex,
            protectedLayer);

        var combinedPairs = new List<DelimiterPairSpan>(balancedPairs.Count + unbalancedPairs.Count);
        combinedPairs.AddRange(balancedPairs);
        combinedPairs.AddRange(unbalancedPairs);
        combinedPairs.Sort(static (a, b) => ResolveSortKey(a).CompareTo(ResolveSortKey(b)));

        MapParagraphPairsToSentences(
            sentences,
            balancedPairs,
            combinedPairs,
            delimiterContextsByToken,
            tokenEnclosingBalancedIndex,
            sentenceDelimiterTrees);

        return combinedPairs;
    }

    private static void ProcessDelimiterChar(
        IReadOnlyList<Token> tokens,
        int index,
        int paragraphIndex,
        Token token,
        char c,
        List<OpenDelimiterFrame> openStack,
        List<DelimiterPairSpan> rawPairs,
        PunctuationTokenFlags[] flagsByToken,
        ref HashSet<int>? consumedDocIndices,
        ref int balancedCount)
    {
        switch (c)
        {
            case '(':
                openStack.Add(new OpenDelimiterFrame('(', DelimiterKind.RoundParen, token.DocumentIndex, token.SentenceIndex, IsQuote: false));
                return;

            case '[':
                openStack.Add(new OpenDelimiterFrame('[', DelimiterKind.SquareBracket, token.DocumentIndex, token.SentenceIndex, IsQuote: false));
                return;

            case '{':
                openStack.Add(new OpenDelimiterFrame('{', DelimiterKind.CurlyBrace, token.DocumentIndex, token.SentenceIndex, IsQuote: false));
                return;

            case '<':
                if (HasMatchingClosingAngleAhead(tokens, index + 1) || IsAngleOmissionStart(tokens, index + 1))
                    openStack.Add(new OpenDelimiterFrame('<', DelimiterKind.AngleBracket, token.DocumentIndex, token.SentenceIndex, IsQuote: false));
                return;

            case ')':
                if (!HasOpenCharOnStack(openStack, '(') && IsRubricationMarkerParen(tokens, index))
                {
                    MarkRubricationTokens(tokens, index, flagsByToken);
                    return;
                }

                CloseMatchingOpener(openStack, '(', DelimiterKind.RoundParen, paragraphIndex, token, rawPairs, ref balancedCount);
                return;

            case ']':
                CloseMatchingOpener(openStack, '[', DelimiterKind.SquareBracket, paragraphIndex, token, rawPairs, ref balancedCount);
                return;

            case '}':
                CloseMatchingOpener(openStack, '{', DelimiterKind.CurlyBrace, paragraphIndex, token, rawPairs, ref balancedCount);
                return;

            case '>':
                if (HasOpenCharOnStack(openStack, '<'))
                    CloseMatchingOpener(openStack, '<', DelimiterKind.AngleBracket, paragraphIndex, token, rawPairs, ref balancedCount);
                return;

            case '«':
            case '„':
            case '‹':
            case '‘':
                DelimiterKind openQuoteKind = HasAnyOpenQuote(openStack) ? DelimiterKind.InnerQuote : DelimiterKind.OuterQuote;
                openStack.Add(new OpenDelimiterFrame(c, openQuoteKind, token.DocumentIndex, token.SentenceIndex, IsQuote: true));
                return;

            case '“':
                if (HasOpenCharOnStack(openStack, '„'))
                {
                    CloseMatchingQuoteOpener(openStack, '„', paragraphIndex, token, rawPairs, isReversedOrMismatched: false, ref balancedCount);
                }
                else
                {
                    DelimiterKind curlyKind = HasAnyOpenQuote(openStack) ? DelimiterKind.InnerQuote : DelimiterKind.OuterQuote;
                    openStack.Add(new OpenDelimiterFrame('“', curlyKind, token.DocumentIndex, token.SentenceIndex, IsQuote: true));
                }
                return;

            case '”':
                CloseMatchingQuoteOpener(openStack, '“', paragraphIndex, token, rawPairs, isReversedOrMismatched: false, ref balancedCount);
                return;

            case '’':
                if (HasOpenCharOnStack(openStack, '‘'))
                    CloseMatchingQuoteOpener(openStack, '‘', paragraphIndex, token, rawPairs, isReversedOrMismatched: false, ref balancedCount);
                return;

            case '›':
                CloseMatchingQuoteOpener(openStack, '‹', paragraphIndex, token, rawPairs, isReversedOrMismatched: false, ref balancedCount);
                return;

            case '»':
                if (HasOpenCharOnStack(openStack, '«'))
                {
                    CloseMatchingQuoteOpener(openStack, '«', paragraphIndex, token, rawPairs, isReversedOrMismatched: false, ref balancedCount);
                }
                else if (TryFindReversedGuillemetCloser(tokens, index, out int reversedCloseLocalIdx))
                {
                    Token wrongCloseTok = tokens[reversedCloseLocalIdx];
                    DelimiterKind revKind = HasAnyOpenQuote(openStack) ? DelimiterKind.InnerQuote : DelimiterKind.OuterQuote;

                    consumedDocIndices ??= [];
                    consumedDocIndices.Add(wrongCloseTok.DocumentIndex);

                    rawPairs.Add(new DelimiterPairSpan(
                        revKind,
                        paragraphIndex,
                        token.SentenceIndex,
                        wrongCloseTok.SentenceIndex,
                        token.DocumentIndex,
                        wrongCloseTok.DocumentIndex,
                        NestingDepth: 0,
                        IsMultiSentence: token.SentenceIndex != wrongCloseTok.SentenceIndex,
                        IsBalanced: true,
                        IsReversedOrMismatched: true));
                    balancedCount++;
                }
                else
                {
                    rawPairs.Add(new DelimiterPairSpan(
                        DelimiterKind.OuterQuote,
                        paragraphIndex,
                        OpenSentenceIndex: -1,
                        token.SentenceIndex,
                        OpenTokenDocIndex: -1,
                        token.DocumentIndex,
                        NestingDepth: 0,
                        IsMultiSentence: false,
                        IsBalanced: false,
                        IsReversedOrMismatched: false));
                }
                return;

            case '"':
                ProcessStraightDoubleQuote(tokens, index, paragraphIndex, token, openStack, rawPairs, ref balancedCount);
                return;

            case '\'':
                ProcessStandaloneSingleQuote(tokens, index, paragraphIndex, token, openStack, rawPairs, ref balancedCount);
                return;
        }
    }

    private static void ProcessStraightDoubleQuote(
        IReadOnlyList<Token> tokens,
        int index,
        int paragraphIndex,
        Token token,
        List<OpenDelimiterFrame> openStack,
        List<DelimiterPairSpan> rawPairs,
        ref int balancedCount)
    {
        if (HasOpenCharOnStack(openStack, '"'))
        {
            CloseMatchingQuoteOpener(openStack, '"', paragraphIndex, token, rawPairs, isReversedOrMismatched: false, ref balancedCount);
            return;
        }

        if (!HasUpcomingChar(tokens, index + 1, '"') &&
            token.HasTrait(TokenTraits.AdjacentToPrevious) &&
            TryFindLatestTypographicQuote(openStack, out char openQuoteChar))
        {
            CloseMatchingQuoteOpener(openStack, openQuoteChar, paragraphIndex, token, rawPairs, isReversedOrMismatched: true, ref balancedCount);
            return;
        }

        DelimiterKind kind = HasAnyOpenQuote(openStack) ? DelimiterKind.InnerQuote : DelimiterKind.OuterQuote;
        openStack.Add(new OpenDelimiterFrame('"', kind, token.DocumentIndex, token.SentenceIndex, IsQuote: true));
    }

    private static void ProcessStandaloneSingleQuote(
        IReadOnlyList<Token> tokens,
        int index,
        int paragraphIndex,
        Token token,
        List<OpenDelimiterFrame> openStack,
        List<DelimiterPairSpan> rawPairs,
        ref int balancedCount)
    {
        if (HasOpenCharOnStack(openStack, '\''))
        {
            CloseMatchingQuoteOpener(openStack, '\'', paragraphIndex, token, rawPairs, isReversedOrMismatched: false, ref balancedCount);
            return;
        }

        if (HasUpcomingChar(tokens, index + 1, '\''))
        {
            DelimiterKind kind = HasAnyOpenQuote(openStack) ? DelimiterKind.InnerQuote : DelimiterKind.OuterQuote;
            openStack.Add(new OpenDelimiterFrame('\'', kind, token.DocumentIndex, token.SentenceIndex, IsQuote: true));
            return;
        }

        if (IsLikelyStandaloneQuote(tokens, index))
        {
            rawPairs.Add(new DelimiterPairSpan(
                DelimiterKind.OuterQuote,
                paragraphIndex,
                token.SentenceIndex,
                CloseSentenceIndex: -1,
                token.DocumentIndex,
                CloseTokenDocIndex: -1,
                NestingDepth: 0,
                IsMultiSentence: false,
                IsBalanced: false,
                IsReversedOrMismatched: false));
        }
    }

    private static void CloseMatchingOpener(
        List<OpenDelimiterFrame> openStack,
        char expectedOpenChar,
        DelimiterKind fallbackKind,
        int paragraphIndex,
        Token closeToken,
        List<DelimiterPairSpan> rawPairs,
        ref int balancedCount)
    {
        int matchIdx = FindLastOpenIndex(openStack, expectedOpenChar);
        if (matchIdx < 0)
        {
            rawPairs.Add(new DelimiterPairSpan(
                fallbackKind,
                paragraphIndex,
                OpenSentenceIndex: -1,
                closeToken.SentenceIndex,
                OpenTokenDocIndex: -1,
                closeToken.DocumentIndex,
                NestingDepth: 0,
                IsMultiSentence: false,
                IsBalanced: false,
                IsReversedOrMismatched: false));
            return;
        }

        for (int k = openStack.Count - 1; k > matchIdx; k--)
        {
            OpenDelimiterFrame orphaned = openStack[k];
            openStack.RemoveAt(k);
            rawPairs.Add(new DelimiterPairSpan(
                orphaned.Kind,
                paragraphIndex,
                orphaned.SentenceIndex,
                CloseSentenceIndex: -1,
                orphaned.TokenDocIndex,
                CloseTokenDocIndex: -1,
                NestingDepth: 0,
                IsMultiSentence: false,
                IsBalanced: false,
                IsReversedOrMismatched: false));
        }

        OpenDelimiterFrame matched = openStack[matchIdx];
        openStack.RemoveAt(matchIdx);
        rawPairs.Add(new DelimiterPairSpan(
            matched.Kind,
            paragraphIndex,
            matched.SentenceIndex,
            closeToken.SentenceIndex,
            matched.TokenDocIndex,
            closeToken.DocumentIndex,
            NestingDepth: 0,
            IsMultiSentence: matched.SentenceIndex != closeToken.SentenceIndex,
            IsBalanced: true,
            IsReversedOrMismatched: false));
        balancedCount++;
    }

    private static void CloseMatchingQuoteOpener(
        List<OpenDelimiterFrame> openStack,
        char expectedOpenChar,
        int paragraphIndex,
        Token closeToken,
        List<DelimiterPairSpan> rawPairs,
        bool isReversedOrMismatched,
        ref int balancedCount)
    {
        int matchIdx = FindLastOpenIndex(openStack, expectedOpenChar);
        if (matchIdx < 0)
        {
            rawPairs.Add(new DelimiterPairSpan(
                DelimiterKind.OuterQuote,
                paragraphIndex,
                OpenSentenceIndex: -1,
                closeToken.SentenceIndex,
                OpenTokenDocIndex: -1,
                closeToken.DocumentIndex,
                NestingDepth: 0,
                IsMultiSentence: false,
                IsBalanced: false,
                IsReversedOrMismatched: false));
            return;
        }

        for (int k = openStack.Count - 1; k > matchIdx; k--)
        {
            OpenDelimiterFrame orphaned = openStack[k];
            openStack.RemoveAt(k);
            rawPairs.Add(new DelimiterPairSpan(
                orphaned.Kind,
                paragraphIndex,
                orphaned.SentenceIndex,
                CloseSentenceIndex: -1,
                orphaned.TokenDocIndex,
                CloseTokenDocIndex: -1,
                NestingDepth: 0,
                IsMultiSentence: false,
                IsBalanced: false,
                IsReversedOrMismatched: false));
        }

        OpenDelimiterFrame matched = openStack[matchIdx];
        openStack.RemoveAt(matchIdx);
        rawPairs.Add(new DelimiterPairSpan(
            matched.Kind,
            paragraphIndex,
            matched.SentenceIndex,
            closeToken.SentenceIndex,
            matched.TokenDocIndex,
            closeToken.DocumentIndex,
            NestingDepth: 0,
            IsMultiSentence: matched.SentenceIndex != closeToken.SentenceIndex,
            IsBalanced: true,
            IsReversedOrMismatched: isReversedOrMismatched));
        balancedCount++;
    }

    private static void DrainRemainingOpeners(
        int paragraphIndex,
        List<OpenDelimiterFrame> openStack,
        List<DelimiterPairSpan> rawPairs)
    {
        for (int i = 0; i < openStack.Count; i++)
        {
            OpenDelimiterFrame frame = openStack[i];
            rawPairs.Add(new DelimiterPairSpan(
                frame.Kind,
                paragraphIndex,
                frame.SentenceIndex,
                CloseSentenceIndex: -1,
                frame.TokenDocIndex,
                CloseTokenDocIndex: -1,
                NestingDepth: 0,
                IsMultiSentence: false,
                IsBalanced: false,
                IsReversedOrMismatched: false));
        }

        openStack.Clear();
    }

    private static void AssignTokenContextsAndNestingDepths(
        IReadOnlyList<Token> tokens,
        List<DelimiterPairSpan> balancedPairs,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        int[] tokenEnclosingBalancedIndex,
        IProtectedSpanLayer? protectedLayer)
    {
        var active = new List<ActiveDelimiterFrame>(8);
        int balancedCursor = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            int docIdx = tok.DocumentIndex;

            for (int a = active.Count - 1; a >= 0; a--)
            {
                if (active[a].Pair.CloseTokenDocIndex <= docIdx)
                    active.RemoveAt(a);
            }

            bool isProtectedAtom = IsProtectedToken(tok, protectedLayer);
            byte depth = (byte)Math.Min(byte.MaxValue, active.Count);
            DelimiterKind enclosingKind = active.Count > 0 ? active[^1].Pair.Kind : DelimiterKind.None;
            int enclosingBalancedIdx = active.Count > 0 ? active[^1].BalancedListIndex : -1;

            if ((uint)docIdx < (uint)delimiterContextsByToken.Length)
            {
                delimiterContextsByToken[docIdx] = new TokenDelimiterContext(
                    depth,
                    enclosingKind,
                    isProtectedAtom,
                    EnclosingPairIndex: -1);
            }

            tokenEnclosingBalancedIndex[docIdxLocal(i)] = enclosingBalancedIdx;

            if ((uint)docIdx < (uint)flagsByToken.Length && active.Count > 0)
            {
                PunctuationTokenFlags enclosureFlags = PunctuationTokenFlags.None;
                for (int a = 0; a < active.Count; a++)
                {
                    DelimiterKind k = active[a].Pair.Kind;
                    if (k is DelimiterKind.OuterQuote or DelimiterKind.InnerQuote)
                        enclosureFlags |= PunctuationTokenFlags.IsInsideQuotes;
                    else if (k is DelimiterKind.RoundParen or DelimiterKind.SquareBracket or DelimiterKind.CurlyBrace or DelimiterKind.AngleBracket)
                        enclosureFlags |= PunctuationTokenFlags.IsInsideParentheses;
                }

                flagsByToken[docIdx] |= enclosureFlags;
            }

            while (balancedCursor < balancedPairs.Count && balancedPairs[balancedCursor].OpenTokenDocIndex < docIdx)
                balancedCursor++;

            if (balancedCursor < balancedPairs.Count && balancedPairs[balancedCursor].OpenTokenDocIndex == docIdx)
            {
                byte pairDepth = (byte)Math.Min(byte.MaxValue, active.Count + 1);
                DelimiterPairSpan updated = balancedPairs[balancedCursor] with { NestingDepth = pairDepth };
                balancedPairs[balancedCursor] = updated;
                active.Add(new ActiveDelimiterFrame(updated, balancedCursor));
                balancedCursor++;
            }
        }

        static int docIdxLocal(int localIndex) => localIndex;
    }

    private static void AssignZeroDelimiterContexts(
        IReadOnlyList<Token> tokens,
        TokenDelimiterContext[] delimiterContextsByToken,
        IProtectedSpanLayer? protectedLayer)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            int docIdx = tok.DocumentIndex;
            if ((uint)docIdx >= (uint)delimiterContextsByToken.Length)
                continue;

            bool isProtectedAtom = IsProtectedToken(tok, protectedLayer);
            delimiterContextsByToken[docIdx] = new TokenDelimiterContext(0, DelimiterKind.None, isProtectedAtom, -1);
        }
    }

    private static void MapParagraphPairsToSentences(
        IReadOnlyList<Sentence> sentences,
        List<DelimiterPairSpan> balancedPairs,
        List<DelimiterPairSpan> combinedPairs,
        TokenDelimiterContext[] delimiterContextsByToken,
        int[] tokenEnclosingBalancedIndex,
        IReadOnlyList<DelimiterPairSpan>[] sentenceDelimiterTrees)
    {
        if (sentences.Count == 0)
            return;

        int firstDocIdx = sentences[0].TokenStartIndex;
        var balancedToCombinedIndex = new Dictionary<int, int>(balancedPairs.Count);
        for (int i = 0; i < balancedPairs.Count; i++)
            balancedToCombinedIndex[i] = i;

        for (int s = 0; s < sentences.Count; s++)
        {
            Sentence sent = sentences[s];
            int sentIdx = sent.SentenceIndex;

            var sentPairs = new List<DelimiterPairSpan>(combinedPairs.Count);
            var balancedToSentenceIdx = new Dictionary<int, int>(balancedPairs.Count);

            for (int c = 0; c < combinedPairs.Count; c++)
            {
                DelimiterPairSpan pair = combinedPairs[c];
                bool applies = pair.IsBalanced
                    ? pair.OpenSentenceIndex <= sentIdx && pair.CloseSentenceIndex >= sentIdx
                    : pair.OpenSentenceIndex == sentIdx || pair.CloseSentenceIndex == sentIdx;

                if (!applies)
                    continue;

                int localPairIndex = sentPairs.Count;
                sentPairs.Add(pair);

                if (pair.IsBalanced)
                {
                    int balancedIdx = FindBalancedIndex(balancedPairs, pair);
                    if (balancedIdx >= 0)
                        balancedToSentenceIdx[balancedIdx] = localPairIndex;
                }
            }

            sentenceDelimiterTrees[sentIdx] = sentPairs.Count == 0 ? [] : sentPairs;

            for (int t = 0; t < sent.Tokens.Count; t++)
            {
                Token tok = sent.Tokens[t];
                int docIdx = tok.DocumentIndex;
                int paraLocalIdx = docIdx - firstDocIdx;
                if ((uint)paraLocalIdx >= (uint)tokenEnclosingBalancedIndex.Length ||
                    (uint)docIdx >= (uint)delimiterContextsByToken.Length)
                {
                    continue;
                }

                int enclosingBalancedIdx = tokenEnclosingBalancedIndex[paraLocalIdx];
                if (enclosingBalancedIdx >= 0 &&
                    balancedToSentenceIdx.TryGetValue(enclosingBalancedIdx, out int sentencePairIdx))
                {
                    TokenDelimiterContext existing = delimiterContextsByToken[docIdx];
                    delimiterContextsByToken[docIdx] = existing with { EnclosingPairIndex = sentencePairIdx };
                }
            }
        }
    }

    private static int FindBalancedIndex(List<DelimiterPairSpan> balancedPairs, DelimiterPairSpan target)
    {
        for (int i = 0; i < balancedPairs.Count; i++)
        {
            if (balancedPairs[i].OpenTokenDocIndex == target.OpenTokenDocIndex &&
                balancedPairs[i].CloseTokenDocIndex == target.CloseTokenDocIndex)
            {
                return i;
            }
        }

        return -1;
    }

    private static bool IsRubricationMarkerParen(IReadOnlyList<Token> tokens, int parenIndex)
    {
        if (parenIndex <= 0)
            return false;

        Token prev = tokens[parenIndex - 1];
        if (!prev.HasTrait(TokenTraits.AdjacentToNext) &&
            tokens[parenIndex].Span.Start != prev.Span.End)
        {
            return false;
        }

        bool isNumberMarker = prev.Kind == TokenKind.Number && prev.Text.Length <= 3;
        bool isLetterMarker = prev.Kind == TokenKind.Word && prev.Text.Length == 1;
        if (!isNumberMarker && !isLetterMarker)
            return false;

        if (parenIndex - 1 == 0)
            return true;

        for (int k = parenIndex - 2; k >= 0; k--)
        {
            Token before = tokens[k];
            if (before.Kind == TokenKind.NewLine)
                return true;

            if (before.Kind == TokenKind.Whitespace)
                continue;

            return before.Kind == TokenKind.Punctuation && before.Text is ":" or ";" or "," or "." or "!" or "?";
        }

        return true;
    }

    private static void MarkRubricationTokens(
        IReadOnlyList<Token> tokens,
        int parenIndex,
        PunctuationTokenFlags[] flagsByToken)
    {
        int markerDoc = tokens[parenIndex - 1].DocumentIndex;
        int parenDoc = tokens[parenIndex].DocumentIndex;

        if ((uint)markerDoc < (uint)flagsByToken.Length)
            flagsByToken[markerDoc] |= PunctuationTokenFlags.IsListRubricMarker;

        if ((uint)parenDoc < (uint)flagsByToken.Length)
            flagsByToken[parenDoc] |= PunctuationTokenFlags.IsListRubricMarker;
    }

    private static bool HasMatchingClosingAngleAhead(IReadOnlyList<Token> tokens, int fromIndex)
    {
        for (int i = fromIndex; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind == TokenKind.ProtectedEntity)
                continue;

            if (tok.Text == ">")
                return true;

            if (tok.Text == "<")
                return false;
        }

        return false;
    }

    private static bool IsAngleOmissionStart(IReadOnlyList<Token> tokens, int fromIndex) =>
        fromIndex < tokens.Count && tokens[fromIndex].Text is "..." or "…";

    private static bool HasUpcomingChar(IReadOnlyList<Token> tokens, int fromIndex, char target)
    {
        for (int i = fromIndex; i < tokens.Count; i++)
        {
            if (tokens[i].Kind is TokenKind.Punctuation or TokenKind.Symbol &&
                tokens[i].Text.Length == 1 &&
                tokens[i].Text[0] == target)
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryFindReversedGuillemetCloser(
        IReadOnlyList<Token> tokens,
        int openIndex,
        out int closeIndex)
    {
        for (int j = openIndex + 1; j < tokens.Count; j++)
        {
            if (tokens[j].Text == "»")
            {
                closeIndex = -1;
                return false;
            }

            if (tokens[j].Text != "«")
                continue;

            for (int k = j + 1; k < tokens.Count; k++)
            {
                if (tokens[k].Text == "«")
                    break;

                if (tokens[k].Text == "»")
                {
                    closeIndex = -1;
                    return false;
                }
            }

            closeIndex = j;
            return true;
        }

        closeIndex = -1;
        return false;
    }

    private static bool TryFindLatestTypographicQuote(List<OpenDelimiterFrame> openStack, out char openChar)
    {
        for (int i = openStack.Count - 1; i >= 0; i--)
        {
            if (openStack[i].OpenChar is '«' or '„' or '“')
            {
                openChar = openStack[i].OpenChar;
                return true;
            }
        }

        openChar = '\0';
        return false;
    }

    private static bool HasOpenCharOnStack(List<OpenDelimiterFrame> openStack, char c) =>
        FindLastOpenIndex(openStack, c) >= 0;

    private static int FindLastOpenIndex(List<OpenDelimiterFrame> openStack, char c)
    {
        for (int i = openStack.Count - 1; i >= 0; i--)
        {
            if (openStack[i].OpenChar == c)
                return i;
        }

        return -1;
    }

    private static bool HasAnyOpenQuote(List<OpenDelimiterFrame> openStack)
    {
        for (int i = 0; i < openStack.Count; i++)
        {
            if (openStack[i].IsQuote)
                return true;
        }

        return false;
    }

    private static bool IsLikelyStandaloneQuote(IReadOnlyList<Token> tokens, int localIndex)
    {
        Token? prev = (uint)(localIndex - 1) < (uint)tokens.Count ? tokens[localIndex - 1] : null;
        Token? next = (uint)(localIndex + 1) < (uint)tokens.Count ? tokens[localIndex + 1] : null;
        return !(prev?.Kind == TokenKind.Word && next?.Kind == TokenKind.Word);
    }

    private static bool IsProtectedToken(Token token, IProtectedSpanLayer? protectedLayer)
    {
        if (token.Kind == TokenKind.ProtectedEntity)
            return true;

        if (protectedLayer is null || protectedLayer.ProtectedFragments.Count == 0)
            return false;

        IReadOnlyList<TextFragment> fragments = protectedLayer.ProtectedFragments;
        for (int i = 0; i < fragments.Count; i++)
        {
            if (fragments[i].Span.OverlapsWith(token.Span))
                return true;
        }

        return false;
    }

    private static int ResolveSortKey(DelimiterPairSpan pair) =>
        pair.OpenTokenDocIndex >= 0 ? pair.OpenTokenDocIndex : pair.CloseTokenDocIndex;


    private readonly record struct OpenDelimiterFrame(
        char OpenChar,
        DelimiterKind Kind,
        int TokenDocIndex,
        int SentenceIndex,
        bool IsQuote);

    private readonly record struct ActiveDelimiterFrame(
        DelimiterPairSpan Pair,
        int BalancedListIndex);
}
