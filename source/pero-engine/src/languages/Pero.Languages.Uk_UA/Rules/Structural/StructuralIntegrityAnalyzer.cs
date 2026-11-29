using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Engine.Analysis;
using Pero.Engine.Structure;

namespace Pero.Languages.Uk_UA.Rules.Structural;

/// <summary>
/// Paragraph-scoped structural integrity analyzer validating paired brackets and quotes across multi-sentence blocks,
/// catching unmatched closing delimiters, and supporting both Ukrainian („“) and English (“”) curly quote conventions.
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
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.StructuralUnpairedQuoteId)
    ];

    protected override void Execute(Paragraph paragraph, IAnalysisContext context, IDiagnosticCollector collector)
    {
        var bracketStack = new Stack<(char OpenChar, Token Token)>();
        var doubleQuotes = new List<Token>();
        var singleQuotes = new List<Token>();

        IReadOnlyList<Token> tokens = paragraph.Tokens;
        for (int i = 0; i < tokens.Count; i++)
        {
            Token token = tokens[i];
            if (token.Kind is not TokenKind.Punctuation and not TokenKind.Symbol || token.Text.Length != 1)
                continue;

            ProcessCharToken(token, tokens, i, bracketStack, doubleQuotes, singleQuotes, collector);
        }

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
            if (bracketStack.TryPeek(out var top) && _bracketPairs[top.OpenChar] == c)
            {
                bracketStack.Pop();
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

    private static bool IsLikelyQuote(IReadOnlyList<Token> tokens, int localIndex)
    {
        Token? prev = (uint)(localIndex - 1) < (uint)tokens.Count ? tokens[localIndex - 1] : null;
        Token? next = (uint)(localIndex + 1) < (uint)tokens.Count ? tokens[localIndex + 1] : null;

        bool insideWord = prev?.Kind == TokenKind.Word && next?.Kind == TokenKind.Word;
        return !insideWord;
    }
}
