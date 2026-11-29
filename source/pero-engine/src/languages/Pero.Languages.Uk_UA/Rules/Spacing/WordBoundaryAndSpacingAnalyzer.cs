using System.Collections.Frozen;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Engine.Data.Lexicon;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Rules.Spacing;

/// <summary>
/// Pre-spelling analyzer detecting glued words, CamelCase joins, split words,
/// PDF mid-word hyphenation across soft newlines, multiple horizontal spaces, and trailing line whitespace.
/// </summary>
public sealed class WordBoundaryAndSpacingAnalyzer : BaseSentenceAnalyzer
{
    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly FrozenSet<string> _brandExceptions;

    public WordBoundaryAndSpacingAnalyzer(
        CompositeLexicon<UkMorphologyTag> lexicon,
        FrozenSet<string> brandExceptions)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(brandExceptions);

        _lexicon = lexicon;
        _brandExceptions = brandExceptions;
    }

    public override string Name => "WordBoundaryAndSpacing";
    public override AnalyzerPhase Phase => AnalyzerPhase.PreSpelling;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingGluedWordsId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingCamelCaseId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingSplitWordId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingPdfHyphenationId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingMultipleSpacesId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingTrailingWhitespaceId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        int skipUntilIndex = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (i <= skipUntilIndex)
                continue;

            Token token = tokens[i];

            if (token.Kind == TokenKind.Whitespace)
            {
                CheckWhitespaceToken(tokens, i, collector);
                continue;
            }

            if (token.Kind == TokenKind.Word)
            {
                if (TryAnalyzeSingleWord(token, context, collector))
                    continue;
            }

            int consumed = TryAnalyzeMultiTokenPatterns(tokens, i, collector);
            if (consumed > 0)
                skipUntilIndex = i + consumed - 1;
        }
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
            ReportReplacement(collector, ws, UkrainianRuleCatalog.SpacingMultipleSpacesId, " ");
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
        if (_brandExceptions.Contains(token.Text) ||
            token.Text.Length < 3 ||
            token.HasTrait(TokenTraits.InvertedCase) ||
            _lexicon.Contains(token.NormalizedText.AsSpan()))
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
        if (token.Text.Length < 6)
            return false;

        if (_lexicon.IsKnownWord(
                token.NormalizedText.AsSpan(),
                context.UserLexicon,
                context.Profile.SessionIgnoredWords))
        {
            return false;
        }

        ReadOnlySpan<char> span = token.NormalizedText.AsSpan();
        for (int split = 3; split <= span.Length - 3; split++)
        {
            ReadOnlySpan<char> left = span[..split];
            ReadOnlySpan<char> right = span[split..];

            if (_lexicon.Contains(left) && _lexicon.Contains(right))
            {
                string suggestion = string.Concat(
                    token.Text.AsSpan(0, split),
                    " ",
                    token.Text.AsSpan(split));

                ReportFixes(
                    collector,
                    token,
                    UkrainianRuleCatalog.SpacingGluedWordsId,
                    [SuggestedFix.Split(token.Span, suggestion, 0.85f)]);
                collector.ClaimSpan(token.Span);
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
        if (TryDetectSplitWord(tokens, startIndex, collector))
            return 3;

        int pdfConsumed = TryDetectPdfHyphenation(tokens, startIndex, collector);
        if (pdfConsumed > 0)
            return pdfConsumed;

        return 0;
    }

    private bool TryDetectSplitWord(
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

        if (_lexicon.Contains(t1.NormalizedText.AsSpan()) && _lexicon.Contains(t3.NormalizedText.AsSpan()))
            return false;

        string combined = string.Concat(t1.NormalizedText, t3.NormalizedText);
        if (combined.Length < 4 || !_lexicon.Contains(combined.AsSpan()))
            return false;

        string suggestion = MatchCapitalization(combined, t1.Text);
        Token[] chunk = [t1, t2, t3];
        var span = TextSpan.FromBounds(t1.Span.Start, t3.Span.End);

        ReportFixes(collector, chunk, UkrainianRuleCatalog.SpacingSplitWordId, [SuggestedFix.Merge(span, suggestion, 0.90f)]);
        collector.ClaimSpan(span);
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
        string combined = string.Concat(t1.NormalizedText, tWord2.NormalizedText);
        if (!_lexicon.Contains(combined.AsSpan()))
            return 0;

        int consumed = word2Idx - i + 1;
        var chunk = new Token[consumed];
        for (int k = 0; k < consumed; k++)
            chunk[k] = tokens[i + k];

        var span = TextSpan.FromBounds(t1.Span.Start, tWord2.Span.End);
        string suggestion = MatchCapitalization(combined, t1.Text);

        ReportFixes(
            collector,
            chunk,
            UkrainianRuleCatalog.SpacingPdfHyphenationId,
            [SuggestedFix.Merge(span, suggestion, 0.95f)]);
        collector.ClaimSpan(span);
        return consumed;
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
