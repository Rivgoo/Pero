using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;

namespace Pero.Languages.Uk_UA.Rules.Structural;

/// <summary>
/// Paragraph-scoped structural integrity analyzer validating paired brackets and quotes across multi-sentence blocks,
/// catching unmatched closing delimiters, reversed guillemets (»слово«, TYP-L02), mixed quote style pairs
/// («слово", TYP-L01), and supporting both Ukrainian („“) and English (“”) curly quote conventions.
/// </summary>
public sealed class StructuralIntegrityAnalyzer : BaseParagraphAnalyzer
{
    private static readonly Dictionary<char, char> _bracketPairs = new()
    {
        ['('] = ')',
        ['['] = ']',
        ['{'] = '}',
        ['«'] = '»',
        ['„'] = '“',
        ['“'] = '”',
        ['‘'] = '’',
        ['‹'] = '›'
    };

    private static readonly HashSet<char> _openBrackets = [.. _bracketPairs.Keys];
    private static readonly HashSet<char> _closeBrackets = [.. _bracketPairs.Values];

    public override string Name => "StructuralIntegrity";

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.StructuralUnmatchedOpenId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.StructuralUnmatchedCloseId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.StructuralUnpairedQuoteId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctReversedOrMixedQuotesId)
    ];

    protected override void Execute(Paragraph paragraph, IAnalysisContext context, IDiagnosticCollector collector)
    {
        var bracketStack = new Stack<(char OpenChar, Token Token)>();
        var doubleQuotes = new List<Token>();
        var singleQuotes = new List<Token>();
        var skippedIndices = new HashSet<int>();

        IReadOnlyList<Token> tokens = paragraph.Tokens;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (skippedIndices.Contains(i))
                continue;

            Token token = tokens[i];
            if (token.Kind is not TokenKind.Punctuation and not TokenKind.Symbol || token.Text.Length != 1)
                continue;

            ProcessCharToken(token, tokens, i, bracketStack, doubleQuotes, singleQuotes, skippedIndices, context, collector);
        }

        ResolveMixedTypographicAndStraightQuotes(bracketStack, doubleQuotes, tokens, paragraph.TokenStartIndex, collector);
        FinalizeUnmatchedOpenBrackets(bracketStack, collector);
        FinalizeQuoteChecks(doubleQuotes, singleQuotes, tokens, paragraph.TokenStartIndex, collector);
    }

    private void ProcessCharToken(
        Token token,
        IReadOnlyList<Token> paragraphTokens,
        int localIndex,
        Stack<(char OpenChar, Token Token)> bracketStack,
        List<Token> doubleQuotes,
        List<Token> singleQuotes,
        HashSet<int> skippedIndices,
        IAnalysisContext context,
        IDiagnosticCollector collector)
    {
        char c = token.Text[0];

        if (c == '“')
        {
            if (bracketStack.TryPeek(out var top) && top.OpenChar == '„')
                bracketStack.Pop();
            else
                bracketStack.Push((c, token));

            return;
        }

        if (_openBrackets.Contains(c))
        {
            bracketStack.Push((c, token));
            return;
        }

        if (_closeBrackets.Contains(c))
        {
            if (c == ')' && IsRubricationClosingParen(paragraphTokens, localIndex))
                return;

            if (bracketStack.TryPeek(out var top) && _bracketPairs[top.OpenChar] == c)
            {
                bracketStack.Pop();
            }
            else if (c == '»' && TryPairReversedGuillemets(paragraphTokens, localIndex, skippedIndices, context, collector))
            {
                return;
            }
            else if (TryPopMatchingFromStack(bracketStack, c, out List<(char OpenChar, Token Token)>? skippedOpens))
            {
                foreach (var unmatchedOpen in skippedOpens!)
                    EmitUnmatchedOpen(unmatchedOpen.Token, unmatchedOpen.OpenChar, collector);
            }
            else
            {
                EmitUnmatchedClose(token, c, collector);
            }

            return;
        }

        if (c == '"')
        {
            doubleQuotes.Add(token);
            return;
        }

        if (c == '\'' && IsLikelyQuote(paragraphTokens, localIndex))
            singleQuotes.Add(token);
    }

    private bool TryPairReversedGuillemets(
        IReadOnlyList<Token> tokens,
        int openIndex,
        HashSet<int> skippedIndices,
        IAnalysisContext context,
        IDiagnosticCollector collector)
    {
        // Look ahead for a matching reversed '«' that is NOT closed before any subsequent '«'
        for (int j = openIndex + 1; j < tokens.Count; j++)
        {
            if (tokens[j].Text == "»")
                return false;

            if (tokens[j].Text != "«")
                continue;

            bool followedByClosingGuillemet = false;
            for (int k = j + 1; k < tokens.Count; k++)
            {
                if (tokens[k].Text == "«")
                    break;

                if (tokens[k].Text == "»")
                {
                    followedByClosingGuillemet = true;
                    break;
                }
            }

            if (followedByClosingGuillemet)
                return false;

            skippedIndices.Add(j);

            if (collector.IsRuleEnabled(UkrainianRuleCatalog.PunctReversedOrMixedQuotesId))
            {
                Token wrongOpen = tokens[openIndex];
                Token wrongClose = tokens[j];
                var fullSpan = TextSpan.FromBounds(wrongOpen.Span.Start, wrongClose.Span.End);
                var swapFix = new SuggestedFix(
                    FixKind.Replace,
                    [new TextEdit(wrongOpen.Span, "«"), new TextEdit(wrongClose.Span, "»")],
                    confidence: 0.92f);

                RuleDescriptor rule = GetRule(UkrainianRuleCatalog.PunctReversedOrMixedQuotesId);
                collector.Report(DiagnosticFactory.FromSpan(
                    rule,
                    fullSpan,
                    context.Document.NormalizedText,
                    [swapFix],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["char"] = "»...«" },
                    0.92f,
                    Name));
            }

            return true;
        }

        return false;
    }

    private void ResolveMixedTypographicAndStraightQuotes(
        Stack<(char OpenChar, Token Token)> bracketStack,
        List<Token> doubleQuotes,
        IReadOnlyList<Token> paragraphTokens,
        int paragraphTokenOffset,
        IDiagnosticCollector collector)
    {
        if (bracketStack.Count == 0 || doubleQuotes.Count % 2 == 0)
            return;

        if (!bracketStack.TryPeek(out var top) || top.OpenChar is not ('«' or '„' or '“'))
            return;

        Token straight = doubleQuotes[^1];
        if (straight.Span.Start <= top.Token.Span.End)
            return;

        int localIdx = straight.DocumentIndex - paragraphTokenOffset;
        Token? prev = (uint)(localIdx - 1) < (uint)paragraphTokens.Count ? paragraphTokens[localIdx - 1] : null;
        if (prev is null || prev.IsWhitespaceOrNewLine)
            return;

        // Confirmed mixed pair: opening « / „ / “ closed by straight "
        bracketStack.Pop();
        doubleQuotes.RemoveAt(doubleQuotes.Count - 1);

        string expectedClose = _bracketPairs[top.OpenChar].ToString();
        var args = new Dictionary<string, string>(StringComparer.Ordinal) { ["char"] = "\"" };
        ReportReplacement(collector, straight, UkrainianRuleCatalog.PunctReversedOrMixedQuotesId, expectedClose, args, confidence: 0.92f);
    }

    private void FinalizeUnmatchedOpenBrackets(
        Stack<(char OpenChar, Token Token)> stack,
        IDiagnosticCollector collector)
    {
        while (stack.Count > 0)
        {
            (char openChar, Token token) = stack.Pop();
            EmitUnmatchedOpen(token, openChar, collector);
        }
    }

    private void FinalizeQuoteChecks(
        List<Token> doubleQuotes,
        List<Token> singleQuotes,
        IReadOnlyList<Token> paragraphTokens,
        int paragraphTokenOffset,
        IDiagnosticCollector collector)
    {
        if (doubleQuotes.Count % 2 != 0)
        {
            Token lastQuote = doubleQuotes[^1];
            int localIdx = lastQuote.DocumentIndex - paragraphTokenOffset;
            string suggestion = GuessCorrectQuote(paragraphTokens, localIdx, "«", "»");
            var args = new Dictionary<string, string>(StringComparer.Ordinal) { ["char"] = "\"" };

            ReportFixes(
                collector,
                lastQuote,
                UkrainianRuleCatalog.StructuralUnpairedQuoteId,
                [
                    SuggestedFix.Replace(lastQuote.Span, suggestion, 0.80f),
                    SuggestedFix.Delete(lastQuote.Span, "fix.delete_symbol", 0.65f)
                ],
                args);
        }

        if (singleQuotes.Count % 2 != 0)
        {
            Token lastQuote = singleQuotes[^1];
            int localIdx = lastQuote.DocumentIndex - paragraphTokenOffset;
            string suggestion = GuessCorrectQuote(paragraphTokens, localIdx, "‘", "’");
            var args = new Dictionary<string, string>(StringComparer.Ordinal) { ["char"] = "'" };

            ReportFixes(
                collector,
                lastQuote,
                UkrainianRuleCatalog.StructuralUnpairedQuoteId,
                [
                    SuggestedFix.Replace(lastQuote.Span, suggestion, 0.80f),
                    SuggestedFix.Delete(lastQuote.Span, "fix.delete_symbol", 0.65f)
                ],
                args);
        }
    }

    private void EmitUnmatchedOpen(Token token, char openChar, IDiagnosticCollector collector)
    {
        var args = new Dictionary<string, string>(StringComparer.Ordinal) { ["char"] = openChar.ToString() };
        ReportFixes(
            collector,
            token,
            UkrainianRuleCatalog.StructuralUnmatchedOpenId,
            [SuggestedFix.Delete(token.Span, "fix.delete_symbol", 0.85f)],
            args);
    }

    private void EmitUnmatchedClose(Token token, char closeChar, IDiagnosticCollector collector)
    {
        var args = new Dictionary<string, string>(StringComparer.Ordinal) { ["char"] = closeChar.ToString() };
        ReportFixes(
            collector,
            token,
            UkrainianRuleCatalog.StructuralUnmatchedCloseId,
            [SuggestedFix.Delete(token.Span, "fix.delete_symbol", 0.85f)],
            args);
    }

    private static bool TryPopMatchingFromStack(
        Stack<(char OpenChar, Token Token)> stack,
        char closeChar,
        out List<(char OpenChar, Token Token)>? skippedOpens)
    {
        skippedOpens = null;
        if (stack.Count == 0)
            return false;

        var buffer = new List<(char OpenChar, Token Token)>();
        while (stack.Count > 0)
        {
            var top = stack.Pop();
            if (_bracketPairs[top.OpenChar] == closeChar)
            {
                skippedOpens = buffer;
                return true;
            }

            buffer.Add(top);
        }

        for (int i = buffer.Count - 1; i >= 0; i--)
            stack.Push(buffer[i]);

        return false;
    }

    private static string GuessCorrectQuote(
        IReadOnlyList<Token> tokens,
        int localIndex,
        string openVariant,
        string closeVariant)
    {
        Token? prev = (uint)(localIndex - 1) < (uint)tokens.Count ? tokens[localIndex - 1] : null;
        Token? next = (uint)(localIndex + 1) < (uint)tokens.Count ? tokens[localIndex + 1] : null;

        bool spaceBefore = prev is null || prev.IsWhitespaceOrNewLine;
        bool spaceAfter = next is null || next.IsWhitespaceOrNewLine;

        if (spaceBefore && !spaceAfter)
            return openVariant;

        if (!spaceBefore && (spaceAfter || next?.Kind == TokenKind.Punctuation))
            return closeVariant;

        return openVariant;
    }

    private static bool IsRubricationClosingParen(IReadOnlyList<Token> tokens, int parenIndex)
    {
        if (parenIndex <= 0)
            return false;

        Token marker = tokens[parenIndex - 1];
        if (marker.Kind is not (TokenKind.Word or TokenKind.Number) || marker.Text.Length > 3)
            return false;

        bool isRubricMarker = marker.Kind == TokenKind.Number ||
            (marker.Text.Length == 1 && char.IsLetter(marker.Text[0]));
        if (!isRubricMarker)
            return false;

        if (parenIndex == 1)
            return true;

        for (int i = parenIndex - 2; i >= 0; i--)
        {
            Token prev = tokens[i];
            if (prev.Kind == TokenKind.NewLine)
                return true;
            if (prev.Kind == TokenKind.Whitespace)
                continue;

            return prev.Kind == TokenKind.Punctuation && prev.Text is ":" or ";" or ".";
        }

        return true;
    }

    private static bool IsLikelyQuote(IReadOnlyList<Token> tokens, int localIndex)
    {
        Token? prev = (uint)(localIndex - 1) < (uint)tokens.Count ? tokens[localIndex - 1] : null;
        Token? next = (uint)(localIndex + 1) < (uint)tokens.Count ? tokens[localIndex + 1] : null;

        bool insideWord = prev?.Kind == TokenKind.Word && next?.Kind == TokenKind.Word;
        return !insideWord;
    }
}
