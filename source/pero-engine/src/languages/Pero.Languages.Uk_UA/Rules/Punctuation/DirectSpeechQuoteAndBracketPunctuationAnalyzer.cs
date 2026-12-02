using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Languages.Uk_UA.Components.Punctuation;

namespace Pero.Languages.Uk_UA.Rules.Punctuation;

/// <summary>
/// Paragraph-scoped post-spelling analyzer validating direct speech formatting (§ 167.I–II),
/// terminal/comma placement relative to closing quotes (§ 164.1 прим. 1–2, § 164.3),
/// and parenthesis/bracket mark placement &amp; omission spacing (§ 155.1 прим. 2–3, § 163).
/// </summary>
public sealed class DirectSpeechQuoteAndBracketPunctuationAnalyzer
    : BaseParagraphAnalyzer, IStructuralTokenRequirement
{
    public override string Name => "DirectSpeechQuoteAndBracketPunctuation";
    public override AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;
    public ParagraphProjectionMode ProjectionMode => ParagraphProjectionMode.FullParagraphTokens;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctDirectSpeechFormatId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctQuoteTerminalPlacementId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctParenTerminalAndMarkPlacementId)
    ];

    protected override void Execute(Paragraph paragraph, IAnalysisContext context, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = paragraph.Tokens;
        if (tokens.Count == 0)
            return;

        context.Document.Annotations.TryGetLayer<IUkClauseTopologyLayer>(out IUkClauseTopologyLayer? topology);

        ValidateMarksAroundClosingQuotes(tokens, topology, collector);
        ValidateMarksAroundParentheses(tokens, collector);
        ValidateDirectSpeechSeams(tokens, topology, collector);
    }

    private void ValidateMarksAroundClosingQuotes(
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer? topology,
        IDiagnosticCollector collector)
    {
        for (int i = 1; i < tokens.Count; i++)
        {
            Token curr = tokens[i];
            if (curr.Kind != TokenKind.Punctuation || curr.Text is not ("»" or "”" or "“"))
                continue;

            Token prev = tokens[i - 1];
            Token? next = i + 1 < tokens.Count ? FindNextNonWhitespace(tokens, i + 1) : null;

            // § 164.1 прим. 2: Duplicate identical ? / ! / ... before and after closing quote ("«Питання?»?")
            if (prev.Kind == TokenKind.Punctuation &&
                prev.Text is "?" or "!" or "…" or "..." &&
                next is { Kind: TokenKind.Punctuation } &&
                string.Equals(prev.Text, next.Text, StringComparison.Ordinal) &&
                !collector.IsSpanClaimed(next.Span))
            {
                ReportFixes(
                    collector,
                    next,
                    UkrainianRuleCatalog.PunctQuoteTerminalPlacementId,
                    [SuggestedFix.Delete(next.Span, "fix.delete_symbol", 0.94f)],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = next.Text },
                    0.94f);
                continue;
            }

            // § 164.1 прим. 1: ".", ",", ";", ":" are NEVER placed before closing quotes ("«слово.»" -> "«слово».")
            // Exempt multi-sentence or colon-introduced direct speech quotes ("А: «Речення.»").
            if (prev.Kind == TokenKind.Punctuation &&
                prev.Text is "." or "," or ";" or ":" &&
                !(prev.Text == "." && IsColonIntroducedOrMultiSentenceQuote(tokens, i)) &&
                !IsAbbreviationDot(tokens, i - 1, topology) &&
                !collector.IsSpanClaimed(prev.Span))
            {
                var span = TextSpan.FromBounds(prev.Span.Start, curr.Span.End);
                string replacement = $"{curr.Text}{prev.Text}";
                ReportFixes(
                    collector,
                    [prev, curr],
                    UkrainianRuleCatalog.PunctQuoteTerminalPlacementId,
                    [SuggestedFix.Replace(span, replacement, 0.94f, "fix.replace")],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = prev.Text },
                    0.94f);
            }
        }
    }

    private void ValidateMarksAroundParentheses(IReadOnlyList<Token> tokens, IDiagnosticCollector collector)
    {
        for (int i = 1; i < tokens.Count; i++)
        {
            Token curr = tokens[i];
            if (curr.Kind != TokenKind.Punctuation)
                continue;

            // § 163.I.6 прим. 1: "(слово,)" -> "(слово)," and "(слово;)" -> "(слово);"
            if (curr.Text == ")" &&
                tokens[i - 1].Kind == TokenKind.Punctuation &&
                tokens[i - 1].Text is "," or ";" &&
                !collector.IsSpanClaimed(tokens[i - 1].Span))
            {
                Token innerMark = tokens[i - 1];
                var span = TextSpan.FromBounds(innerMark.Span.Start, curr.Span.End);
                ReportFixes(
                    collector,
                    [innerMark, curr],
                    UkrainianRuleCatalog.PunctParenTerminalAndMarkPlacementId,
                    [SuggestedFix.Replace(span, $"){innerMark.Text}", 0.93f, "fix.replace")],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = innerMark.Text },
                    0.93f);
            }

            // § 163.I.2 прим.: "(речення.)." -> "(речення.)"
            if (curr.Text == "." &&
                i >= 2 &&
                tokens[i - 1].Kind == TokenKind.Punctuation &&
                tokens[i - 1].Text == ")" &&
                tokens[i - 2].Kind == TokenKind.Punctuation &&
                tokens[i - 2].Text is "." or "!" or "?" &&
                !collector.IsSpanClaimed(curr.Span))
            {
                ReportFixes(
                    collector,
                    curr,
                    UkrainianRuleCatalog.PunctParenTerminalAndMarkPlacementId,
                    [SuggestedFix.Delete(curr.Span, "fix.delete_symbol", 0.92f)],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = "." },
                    0.92f);
            }
        }
    }

    private void ValidateDirectSpeechSeams(
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer? topology,
        IDiagnosticCollector collector)
    {
        for (int i = 0; i + 2 < tokens.Count; i++)
        {
            // § 167.I.3.2: "«П». — сказав він" -> "«П», — сказав він"
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Punctuation || tok.Text is not ("»" or "”"))
                continue;

            Token? periodTok = FindNextNonWhitespace(tokens, i + 1);
            if (periodTok is not { Kind: TokenKind.Punctuation, Text: "." })
                continue;

            int periodIdx = IndexOfToken(tokens, i + 1, periodTok);
            Token? dashTok = FindNextNonWhitespace(tokens, periodIdx + 1);
            if (dashTok is not { Kind: TokenKind.Punctuation, Text: "—" })
                continue;

            int dashIdx = IndexOfToken(tokens, periodIdx + 1, dashTok);
            Token? attrWord = FindNextNonWhitespace(tokens, dashIdx + 1);
            if (attrWord is null || attrWord.Kind != TokenKind.Word || !char.IsLower(attrWord.Text[0]))
                continue;

            if (topology is not null &&
                (topology.GetTokenFlags(attrWord.DocumentIndex) & PunctuationTokenFlags.IsSpeechReportingVerb) == 0)
            {
                continue;
            }

            if (collector.IsSpanClaimed(periodTok.Span))
                continue;

            ReportFixes(
                collector,
                periodTok,
                UkrainianRuleCatalog.PunctDirectSpeechFormatId,
                [SuggestedFix.Replace(periodTok.Span, ",", 0.94f, "fix.replace")],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = "." },
                0.94f);
        }
    }

    private static bool IsColonIntroducedOrMultiSentenceQuote(IReadOnlyList<Token> tokens, int closeQuoteIdx)
    {
        for (int i = closeQuoteIdx - 1; i >= 0; i--)
        {
            if (tokens[i].Kind == TokenKind.Punctuation && tokens[i].Text is "«" or "„")
            {
                for (int k = i - 1; k >= 0; k--)
                {
                    if (!tokens[k].IsWhitespaceOrNewLine)
                        return tokens[k].Kind == TokenKind.Punctuation && tokens[k].Text == ":";
                }

                return false;
            }
        }

        return false;
    }

    private static bool IsAbbreviationDot(
        IReadOnlyList<Token> tokens,
        int dotIdx,
        IUkClauseTopologyLayer? topology)
    {
        if (dotIdx <= 0 || tokens[dotIdx - 1].Kind != TokenKind.Word)
            return false;

        Token prevWord = tokens[dotIdx - 1];
        if (topology is not null &&
            (topology.GetTokenFlags(prevWord.DocumentIndex) & PunctuationTokenFlags.IsAbbrevDotRequired) != 0)
        {
            return true;
        }

        return prevWord.Text.Length <= 2;
    }

    private static Token? FindNextNonWhitespace(IReadOnlyList<Token> tokens, int from)
    {
        for (int i = from; i < tokens.Count; i++)
        {
            if (!tokens[i].IsWhitespaceOrNewLine)
                return tokens[i];
        }

        return null;
    }

    private static int IndexOfToken(IReadOnlyList<Token> tokens, int from, Token target)
    {
        for (int i = from; i < tokens.Count; i++)
        {
            if (ReferenceEquals(tokens[i], target))
                return i;
        }

        return -1;
    }
}
