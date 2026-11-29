using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Engine.Analysis;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Rules.Typography;

/// <summary>
/// Validates Ukrainian punctuation spacing, grouped exclamation/question runs, double hyphens,
/// asymmetric em-dash spacing, bracket/quote spacing (including contextual U+201C), and lexicon-verified apostrophe spacing.
/// </summary>
public sealed class PunctuationAnalyzer : BaseSentenceAnalyzer
{
    private static readonly HashSet<string> _terminalPunctuation = new(StringComparer.Ordinal) { ".", ",", ";", ":" };
    private static readonly HashSet<string> _noSpaceBeforePunctuation = new(StringComparer.Ordinal) { ".", ",", ";", ":", "!", "?", "…" };

    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly IUkrainianSegmentationProfile _segmentationProfile;

    public PunctuationAnalyzer(
        CompositeLexicon<UkMorphologyTag> lexicon,
        IUkrainianSegmentationProfile segmentationProfile)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(segmentationProfile);

        _lexicon = lexicon;
        _segmentationProfile = segmentationProfile;
    }

    public override string Name => "Punctuation";

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctSpaceBeforeId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctMissingSpaceAfterId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctDoubleId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctExcessiveExclamationId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctExcessiveQuestionId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctSpaceBeforeApostropheId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctSpaceAfterApostropheId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctHyphenForDashId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctDoubleHyphenId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctMissingSpaceDashId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctSpaceInsideQuotesId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctSpaceInsideParenthesesId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctMissingSpaceBeforeParenthesisId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != TokenKind.Punctuation)
                continue;

            CheckApostropheSpacing(tokens, i, collector);
            CheckExcessivePunctuation(tokens[i], collector);
            CheckDashUsage(tokens, i, collector);
            CheckPunctuationSpacing(tokens, i, collector);
            CheckBracketAndQuoteSpacing(tokens, i, collector);
        }
    }

    private void CheckApostropheSpacing(IReadOnlyList<Token> tokens, int i, IDiagnosticCollector collector)
    {
        Token token = tokens[i];
        if (token.Text is not ("'" or "’" or "ʼ" or "`" or "´"))
            return;

        Token? prev = i > 0 ? tokens[i - 1] : null;
        Token? next = i + 1 < tokens.Count ? tokens[i + 1] : null;

        if (prev?.Kind == TokenKind.Whitespace && next?.Kind == TokenKind.Word && i > 1)
        {
            Token prevWord = tokens[i - 2];
            if (prevWord.Kind == TokenKind.Word && IsValidApostropheWord(prevWord, next))
            {
                ReportReplacement(
                    collector,
                    [prevWord, prev, token, next],
                    UkrainianRuleCatalog.PunctSpaceBeforeApostropheId,
                    $"{prevWord.Text}{token.Text}{next.Text}");
            }
        }

        if (prev?.Kind == TokenKind.Word && next?.Kind == TokenKind.Whitespace && i + 2 < tokens.Count)
        {
            Token nextWord = tokens[i + 2];
            if (nextWord.Kind == TokenKind.Word && IsValidApostropheWord(prev, nextWord))
            {
                ReportReplacement(
                    collector,
                    [prev, token, next, nextWord],
                    UkrainianRuleCatalog.PunctSpaceAfterApostropheId,
                    $"{prev.Text}{token.Text}{nextWord.Text}");
            }
        }
    }

    private bool IsValidApostropheWord(Token leftWord, Token rightWord)
    {
        string combined = $"{leftWord.NormalizedText}'{rightWord.NormalizedText}".ToLower(UkrainianLexer.UkCulture);
        return _lexicon.Contains(combined.AsSpan());
    }

    private void CheckExcessivePunctuation(Token token, IDiagnosticCollector collector)
    {
        if (token.Text.Length <= 1)
            return;

        if (token.Text[0] == '!' && AreAllEqual(token.Text, '!'))
            ReportReplacement(collector, token, UkrainianRuleCatalog.PunctExcessiveExclamationId, "!");
        else if (token.Text[0] == '?' && AreAllEqual(token.Text, '?'))
            ReportReplacement(collector, token, UkrainianRuleCatalog.PunctExcessiveQuestionId, "?");
    }

    private void CheckDashUsage(IReadOnlyList<Token> tokens, int i, IDiagnosticCollector collector)
    {
        Token token = tokens[i];

        if (token.Text == "-")
        {
            Token? prevSpace = i > 0 ? tokens[i - 1] : null;
            Token? nextSpace = i + 1 < tokens.Count ? tokens[i + 1] : null;

            if (prevSpace?.Kind == TokenKind.Whitespace && nextSpace?.Kind == TokenKind.Whitespace)
            {
                Token? prevWord = i > 1 ? tokens[i - 2] : null;
                Token? nextWord = i + 2 < tokens.Count ? tokens[i + 2] : null;

                // Spaced numeric ranges ("10 - 20") are handled by NumberAndUnitAnalyzer (en-dash without spaces).
                if (prevWord?.Kind == TokenKind.Number && nextWord?.Kind == TokenKind.Number)
                    return;

                var chunk = new List<Token>(5);
                if (prevWord is not null)
                    chunk.Add(prevWord);

                chunk.Add(prevSpace);
                chunk.Add(token);
                chunk.Add(nextSpace);

                if (nextWord is not null)
                    chunk.Add(nextWord);

                string suggestion = $"{prevWord?.Text ?? string.Empty} — {nextWord?.Text ?? string.Empty}";
                ReportReplacement(collector, chunk, UkrainianRuleCatalog.PunctHyphenForDashId, suggestion);
            }

            return;
        }

        if (token.Text.Length >= 2 && AreAllEqual(token.Text, '-'))
        {
            ReportReplacement(collector, token, UkrainianRuleCatalog.PunctDoubleHyphenId, "—");
            return;
        }

        if (token.Text == "—")
            CheckEmDashSpacing(tokens, i, token, collector);
    }

    private void CheckEmDashSpacing(IReadOnlyList<Token> tokens, int i, Token dashToken, IDiagnosticCollector collector)
    {
        Token? prev = i > 0 ? tokens[i - 1] : null;
        Token? next = i + 1 < tokens.Count ? tokens[i + 1] : null;

        bool missingBefore = prev is { Kind: TokenKind.Word };
        bool missingAfter = next is { Kind: TokenKind.Word };

        if (missingBefore && missingAfter)
        {
            ReportReplacement(
                collector,
                [prev!, dashToken, next!],
                UkrainianRuleCatalog.PunctMissingSpaceDashId,
                $"{prev!.Text} — {next!.Text}");
            return;
        }

        if (missingBefore && next?.Kind == TokenKind.Whitespace)
        {
            Token? nextWord = i + 2 < tokens.Count ? tokens[i + 2] : null;
            if (nextWord is { Kind: TokenKind.Word })
            {
                ReportReplacement(
                    collector,
                    [prev!, dashToken, next, nextWord],
                    UkrainianRuleCatalog.PunctMissingSpaceDashId,
                    $"{prev!.Text} — {nextWord.Text}");
            }
            else
            {
                ReportReplacement(
                    collector,
                    [prev!, dashToken],
                    UkrainianRuleCatalog.PunctMissingSpaceDashId,
                    $"{prev!.Text} —");
            }

            return;
        }

        if (prev?.Kind == TokenKind.Whitespace && missingAfter)
        {
            Token? prevWord = i > 1 ? tokens[i - 2] : null;
            if (prevWord is { Kind: TokenKind.Word })
            {
                ReportReplacement(
                    collector,
                    [prevWord, prev, dashToken, next!],
                    UkrainianRuleCatalog.PunctMissingSpaceDashId,
                    $"{prevWord.Text} — {next!.Text}");
            }
            else if (prevWord is not null)
            {
                ReportReplacement(
                    collector,
                    [dashToken, next!],
                    UkrainianRuleCatalog.PunctMissingSpaceDashId,
                    $"— {next!.Text}");
            }
        }
    }

    private void CheckPunctuationSpacing(IReadOnlyList<Token> tokens, int i, IDiagnosticCollector collector)
    {
        Token token = tokens[i];

        if (_noSpaceBeforePunctuation.Contains(token.Text) &&
            i > 0 &&
            tokens[i - 1].Kind == TokenKind.Whitespace)
        {
            Token? prevWord = i > 1 ? tokens[i - 2] : null;
            if (prevWord is not null && !prevWord.IsWhitespaceOrNewLine)
            {
                ReportReplacement(
                    collector,
                    [prevWord, tokens[i - 1], token],
                    UkrainianRuleCatalog.PunctSpaceBeforeId,
                    $"{prevWord.Text}{token.Text}");
            }
        }

        if (_terminalPunctuation.Contains(token.Text) && i + 1 < tokens.Count)
        {
            Token next = tokens[i + 1];
            if (next.Kind == TokenKind.Word)
            {
                ReportReplacement(
                    collector,
                    [token, next],
                    UkrainianRuleCatalog.PunctMissingSpaceAfterId,
                    $"{token.Text} {next.Text}");
            }
            else if (next.Kind == TokenKind.Punctuation &&
                     _terminalPunctuation.Contains(next.Text) &&
                     !IsAbbreviationTerminalFollowedByComma(tokens, i, token, next))
            {
                ReportReplacement(
                    collector,
                    [token, next],
                    UkrainianRuleCatalog.PunctDoubleId,
                    token.Text);
            }
        }
    }

    private bool IsAbbreviationTerminalFollowedByComma(
        IReadOnlyList<Token> tokens,
        int dotIndex,
        Token current,
        Token next)
    {
        if (current.Text != "." || next.Text is not ("," or ";" or ":"))
            return false;

        Token? prev = dotIndex > 0 ? tokens[dotIndex - 1] : null;
        if (prev is not { Kind: TokenKind.Word })
            return false;

        if (prev.Text.Length == 1 && char.IsUpper(prev.Text[0]))
            return true;

        string lower = prev.NormalizedText;
        if (_segmentationProfile.StructuralAbbreviations.Contains(lower) ||
            _segmentationProfile.TitleAbbreviations.Contains(lower) ||
            _segmentationProfile.UnitAbbreviations.Contains(lower))
        {
            return true;
        }

        var (prevDot, prevDotIdx) = tokens.GetPreviousSignificantWithIndex(dotIndex - 1);
        if (prevDot?.Text == ".")
        {
            var (firstPart, _) = tokens.GetPreviousSignificantWithIndex(prevDotIdx);
            if (firstPart is { Kind: TokenKind.Word })
            {
                string composite = $"{firstPart.NormalizedText}.{lower}";
                if (_segmentationProfile.StructuralAbbreviations.Contains(composite) ||
                    _segmentationProfile.UnitAbbreviations.Contains(composite))
                {
                    return true;
                }
            }
        }
        else if (prevDot?.Text == "-")
        {
            var (hyphenDot, hyphenDotIdx) = tokens.GetPreviousSignificantWithIndex(prevDotIdx);
            if (hyphenDot?.Text == ".")
            {
                var (firstPart, _) = tokens.GetPreviousSignificantWithIndex(hyphenDotIdx);
                if (firstPart is { Kind: TokenKind.Word } &&
                    _segmentationProfile.StructuralAbbreviations.Contains($"{firstPart.NormalizedText}.-{lower}"))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void CheckBracketAndQuoteSpacing(IReadOnlyList<Token> tokens, int i, IDiagnosticCollector collector)
    {
        Token token = tokens[i];

        if (token.Text is "(" or "[" or "«" or "„")
        {
            if (token.Text is "(" or "[" && i > 0 && tokens[i - 1].Kind == TokenKind.Word)
            {
                ReportReplacement(
                    collector,
                    [tokens[i - 1], token],
                    UkrainianRuleCatalog.PunctMissingSpaceBeforeParenthesisId,
                    $"{tokens[i - 1].Text} {token.Text}");
            }

            RuleId insideRule = token.Text is "«" or "„"
                ? UkrainianRuleCatalog.PunctSpaceInsideQuotesId
                : UkrainianRuleCatalog.PunctSpaceInsideParenthesesId;

            CheckOpeningDelimiterSpacing(tokens, i, insideRule, collector);
            return;
        }

        if (token.Text == "“")
        {
            if (HasUnclosedOpeningQuote(tokens, i, "„", "“"))
                CheckClosingDelimiterSpacing(tokens, i, UkrainianRuleCatalog.PunctSpaceInsideQuotesId, collector);
            else
                CheckOpeningDelimiterSpacing(tokens, i, UkrainianRuleCatalog.PunctSpaceInsideQuotesId, collector);

            return;
        }

        if (token.Text is ")" or "]" or "»" or "”")
        {
            RuleId insideRule = token.Text is "»" or "”"
                ? UkrainianRuleCatalog.PunctSpaceInsideQuotesId
                : UkrainianRuleCatalog.PunctSpaceInsideParenthesesId;

            CheckClosingDelimiterSpacing(tokens, i, insideRule, collector);
        }
    }

    private void CheckOpeningDelimiterSpacing(
        IReadOnlyList<Token> tokens,
        int i,
        RuleId ruleId,
        IDiagnosticCollector collector)
    {
        if (i + 2 < tokens.Count &&
            tokens[i + 1].Kind == TokenKind.Whitespace &&
            tokens[i + 2].Kind == TokenKind.Word)
        {
            ReportReplacement(
                collector,
                [tokens[i], tokens[i + 1], tokens[i + 2]],
                ruleId,
                $"{tokens[i].Text}{tokens[i + 2].Text}");
        }
    }

    private void CheckClosingDelimiterSpacing(
        IReadOnlyList<Token> tokens,
        int i,
        RuleId ruleId,
        IDiagnosticCollector collector)
    {
        if (i > 1 &&
            tokens[i - 1].Kind == TokenKind.Whitespace &&
            tokens[i - 2].Kind == TokenKind.Word)
        {
            ReportReplacement(
                collector,
                [tokens[i - 2], tokens[i - 1], tokens[i]],
                ruleId,
                $"{tokens[i - 2].Text}{tokens[i].Text}");
        }
    }

    private static bool HasUnclosedOpeningQuote(IReadOnlyList<Token> tokens, int upToIndex, string openQuote, string closeQuote)
    {
        int depth = 0;
        for (int idx = 0; idx < upToIndex; idx++)
        {
            if (tokens[idx].Text == openQuote)
                depth++;
            else if (tokens[idx].Text == closeQuote && depth > 0)
                depth--;
        }

        return depth > 0;
    }

    private static bool AreAllEqual(string text, char expected)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != expected)
                return false;
        }

        return true;
    }
}
