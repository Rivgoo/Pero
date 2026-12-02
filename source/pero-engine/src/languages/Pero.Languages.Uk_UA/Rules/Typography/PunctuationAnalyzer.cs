using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Structure;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Rules.Typography;

/// <summary>
/// Validates Ukrainian punctuation spacing, malformed ellipses (respecting Правопис § 163 ?.. / !.. / ?!..),
/// grouped exclamation/question runs, double hyphens/dashes, asymmetric em-dash/slash/hyphen spacing,
/// duplicate periods around closing delimiters, bracket/quote spacing, bigram-gated mobile double-space
/// period insertions, and lexicon-verified apostrophe spacing.
/// </summary>
public sealed class PunctuationAnalyzer : BaseSentenceAnalyzer
{
    private static readonly HashSet<string> _terminalPunctuation = new(StringComparer.Ordinal) { ".", ",", ";", ":" };
    private static readonly HashSet<string> _noSpaceBeforePunctuation = new(StringComparer.Ordinal) { ".", ",", ";", ":", "!", "?", "…" };

    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly IUkrainianSegmentationProfile _segmentationProfile;
    private readonly NgramLanguageModel _ngramModel;

    public PunctuationAnalyzer(
        CompositeLexicon<UkMorphologyTag> lexicon,
        IUkrainianSegmentationProfile segmentationProfile,
        NgramLanguageModel? ngramModel = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(segmentationProfile);

        _lexicon = lexicon;
        _segmentationProfile = segmentationProfile;
        _ngramModel = ngramModel ?? NgramLanguageModel.Empty(LanguageCode.UkUa);
    }

    public override string Name => "Punctuation";

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctSpaceBeforeId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctMissingSpaceAfterId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctDoubleId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctMalformedEllipsisId),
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

            if (collector.IsSpanClaimed(tokens[i].Span))
                continue;

            CheckApostropheSpacing(tokens, i, collector);
            CheckExcessivePunctuation(tokens, i, collector);
            CheckDashAndSlashUsage(tokens, i, collector);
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
        string combined = UkrainianWordNormalizer.NormalizeForLexicon(
            $"{leftWord.NormalizedText}'{rightWord.NormalizedText}".ToLower(UkrainianLexer.UkCulture));
        return _lexicon.Contains(combined.AsSpan());
    }

    private void CheckExcessivePunctuation(IReadOnlyList<Token> tokens, int i, IDiagnosticCollector collector)
    {
        Token token = tokens[i];
        if (token.Text.Length <= 1)
            return;

        if (token.Text[0] == '!' && AreAllEqual(token.Text, '!'))
        {
            ReportReplacement(collector, token, UkrainianRuleCatalog.PunctExcessiveExclamationId, "!");
            return;
        }

        if (token.Text[0] == '?' && AreAllEqual(token.Text, '?'))
        {
            ReportReplacement(collector, token, UkrainianRuleCatalog.PunctExcessiveQuestionId, "?");
            return;
        }

        // TYP-E04 / TYP-K18: Malformed ellipsis (".." or "...."+), honoring Ukrainian Правопис § 163 ("?!..", "?..", "!..")
        if (token.Text[0] == '.' && AreAllEqual(token.Text, '.') && token.Text.Length != 3)
        {
            if (token.Text.Length == 2 &&
                i > 0 &&
                token.HasTrait(TokenTraits.AdjacentToPrevious) &&
                tokens[i - 1].Kind == TokenKind.Punctuation &&
                (tokens[i - 1].Text.Contains('!') || tokens[i - 1].Text.Contains('?')))
            {
                return;
            }

            List<SuggestedFix> fixes = token.Text.Length == 2
                ? [SuggestedFix.Replace(token.Span, "...", 0.90f), SuggestedFix.Replace(token.Span, ".", 0.78f)]
                : [SuggestedFix.Replace(token.Span, "...", 0.92f)];

            ReportFixes(collector, token, UkrainianRuleCatalog.PunctMalformedEllipsisId, fixes, confidence: 0.90f);
        }
    }

    private void CheckDashAndSlashUsage(IReadOnlyList<Token> tokens, int i, IDiagnosticCollector collector)
    {
        Token token = tokens[i];

        if (token.Text == "-")
        {
            Token? prev = i > 0 ? tokens[i - 1] : null;
            Token? next = i + 1 < tokens.Count ? tokens[i + 1] : null;

            if (prev?.Kind == TokenKind.Whitespace && next?.Kind == TokenKind.Whitespace)
            {
                Token? prevWord = i > 1 ? tokens[i - 2] : null;
                Token? nextWord = i + 2 < tokens.Count ? tokens[i + 2] : null;

                if (prevWord?.Kind == TokenKind.Number && nextWord?.Kind == TokenKind.Number)
                    return;

                var chunk = new List<Token>(5);
                if (prevWord is not null)
                    chunk.Add(prevWord);

                chunk.Add(prev);
                chunk.Add(token);
                chunk.Add(next);

                if (nextWord is not null)
                    chunk.Add(nextWord);

                string suggestion = $"{prevWord?.Text ?? string.Empty} — {nextWord?.Text ?? string.Empty}";
                ReportReplacement(collector, chunk, UkrainianRuleCatalog.PunctHyphenForDashId, suggestion);
                return;
            }

            // TYP-L09: Asymmetric spacing around compound hyphen ("будь -який" or "будь- який" -> "будь-який")
            if (prev?.Kind == TokenKind.Whitespace && next?.Kind == TokenKind.Word && i > 1 && tokens[i - 2].Kind == TokenKind.Word)
            {
                Token leftWord = tokens[i - 2];
                string compound = UkrainianWordNormalizer.NormalizeForLexicon($"{leftWord.NormalizedText}-{next.NormalizedText}");
                if (_lexicon.Contains(compound.AsSpan()))
                {
                    ReportReplacement(
                        collector,
                        [leftWord, prev, token, next],
                        UkrainianRuleCatalog.PunctSpaceBeforeId,
                        $"{leftWord.Text}-{next.Text}");
                }
            }
            else if (prev?.Kind == TokenKind.Word && next?.Kind == TokenKind.Whitespace && i + 2 < tokens.Count && tokens[i + 2].Kind == TokenKind.Word)
            {
                Token rightWord = tokens[i + 2];
                string compound = UkrainianWordNormalizer.NormalizeForLexicon($"{prev.NormalizedText}-{rightWord.NormalizedText}");
                if (_lexicon.Contains(compound.AsSpan()))
                {
                    ReportReplacement(
                        collector,
                        [prev, token, next, rightWord],
                        UkrainianRuleCatalog.PunctSpaceBeforeId,
                        $"{prev.Text}-{rightWord.Text}");
                }
            }

            return;
        }

        if (token.Text.Length >= 2 && AreAllEqual(token.Text, '-'))
        {
            ReportReplacement(collector, token, UkrainianRuleCatalog.PunctDoubleHyphenId, "—");
            return;
        }

        // TYP-L15: Repeated em-dash or en-dash ("——" or "––")
        if (token.Text is "—" or "–" &&
            i + 1 < tokens.Count &&
            tokens[i + 1].HasTrait(TokenTraits.AdjacentToPrevious) &&
            tokens[i + 1].Text == token.Text)
        {
            ReportReplacement(collector, [token, tokens[i + 1]], UkrainianRuleCatalog.PunctDoubleHyphenId, "—");
            return;
        }

        if (token.Text == "—")
        {
            CheckEmDashSpacing(tokens, i, token, collector);
            return;
        }

        // TYP-L08: Asymmetric spacing around slash ("так /ні" or "так/ ні")
        if (token.Text == "/")
            CheckAsymmetricSlashSpacing(tokens, i, token, collector);
    }

    private void CheckAsymmetricSlashSpacing(IReadOnlyList<Token> tokens, int i, Token slash, IDiagnosticCollector collector)
    {
        if (i > 1 &&
            i + 1 < tokens.Count &&
            tokens[i - 2].Kind == TokenKind.Word &&
            tokens[i - 1].Kind == TokenKind.Whitespace &&
            tokens[i + 1].Kind == TokenKind.Word)
        {
            Token left = tokens[i - 2];
            Token right = tokens[i + 1];
            ReportSlashSpacingFixes(collector, [left, tokens[i - 1], slash, right], left, right);
        }
        else if (i > 0 &&
                 i + 2 < tokens.Count &&
                 tokens[i - 1].Kind == TokenKind.Word &&
                 tokens[i + 1].Kind == TokenKind.Whitespace &&
                 tokens[i + 2].Kind == TokenKind.Word)
        {
            Token left = tokens[i - 1];
            Token right = tokens[i + 2];
            ReportSlashSpacingFixes(collector, [left, slash, tokens[i + 1], right], left, right);
        }
    }

    private void ReportSlashSpacingFixes(IDiagnosticCollector collector, Token[] chunk, Token left, Token right)
    {
        var span = TextSpan.FromBounds(left.Span.Start, right.Span.End);
        bool preferUnspaced = IsUnspacedSlashPair(left, right);
        float unspacedConf = preferUnspaced ? 0.90f : 0.72f;
        float spacedConf = preferUnspaced ? 0.72f : 0.90f;

        SuggestedFix[] fixes = preferUnspaced
            ? [SuggestedFix.Replace(span, $"{left.Text}/{right.Text}", unspacedConf), SuggestedFix.Replace(span, $"{left.Text} / {right.Text}", spacedConf)]
            : [SuggestedFix.Replace(span, $"{left.Text} / {right.Text}", spacedConf), SuggestedFix.Replace(span, $"{left.Text}/{right.Text}", unspacedConf)];

        ReportFixes(collector, chunk, UkrainianRuleCatalog.PunctSpaceBeforeId, fixes);
    }

    private static bool IsUnspacedSlashPair(Token left, Token right)
    {
        if (left.NormalizedText is "і" or "та" && right.NormalizedText == "або")
            return true;

        if (left.HasTrait(TokenTraits.ContainsDigits) || right.HasTrait(TokenTraits.ContainsDigits))
            return true;

        return left.Text.Length <= 3 && right.Text.Length <= 3;
    }

    private void CheckEmDashSpacing(IReadOnlyList<Token> tokens, int i, Token dashToken, IDiagnosticCollector collector)
    {
        Token? prev = i > 0 ? tokens[i - 1] : null;
        Token? next = i + 1 < tokens.Count ? tokens[i + 1] : null;

        // TYP-L11: Comma immediately before em-dash without space ("слово,— інше" -> "слово, — інше")
        if (prev is { Kind: TokenKind.Punctuation, Text: "," } && dashToken.HasTrait(TokenTraits.AdjacentToPrevious))
        {
            ReportReplacement(collector, [prev, dashToken], UkrainianRuleCatalog.PunctMissingSpaceDashId, ", —");
            return;
        }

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

        else if (prev is null && missingAfter)
        {
            ReportReplacement(
                collector,
                [dashToken, next!],
                UkrainianRuleCatalog.PunctMissingSpaceDashId,
                $"— {next!.Text}");
        }
        else if (prev?.Kind == TokenKind.Whitespace && missingAfter)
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

        // TYP-L05: Duplicate period inside and outside closing parenthesis/quote ("(додому.)." -> "(додому).")
        if (token.Text == "." &&
            i + 2 < tokens.Count &&
            tokens[i + 1].HasTrait(TokenTraits.AdjacentToPrevious) &&
            tokens[i + 1].Text is ")" or "»" or "”" &&
            tokens[i + 2].HasTrait(TokenTraits.AdjacentToPrevious) &&
            tokens[i + 2].Text == ".")
        {
            ReportReplacement(
                collector,
                [token, tokens[i + 1], tokens[i + 2]],
                UkrainianRuleCatalog.PunctDoubleId,
                $"{tokens[i + 1].Text}.");
            return;
        }

        // TYP-G06: Bigram-gated mobile double-space period ("Я пішов. додому" -> "Я пішов додому")
        if (token.Text == "." &&
            !_ngramModel.IsEmpty &&
            i > 0 &&
            i + 2 < tokens.Count &&
            tokens[i - 1].Kind == TokenKind.Word &&
            tokens[i + 1].Kind == TokenKind.Whitespace &&
            tokens[i + 2].Kind == TokenKind.Word &&
            tokens[i + 2].HasTrait(TokenTraits.AllLower) &&
            !IsAbbreviationDot(tokens, i))
        {
            Token prevWord = tokens[i - 1];
            Token nextWord = tokens[i + 2];
            byte bi = _ngramModel.GetBigramScore(
                MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(prevWord.NormalizedText)),
                MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(nextWord.NormalizedText)));
            if (bi >= 80)
            {
                string capitalizedNext = char.ToUpper(nextWord.Text[0], UkrainianLexer.UkCulture) + nextWord.Text[1..];
                Token[] chunk = [prevWord, token, tokens[i + 1], nextWord];
                var span = TextSpan.FromBounds(prevWord.Span.Start, nextWord.Span.End);
                ReportFixes(
                    collector,
                    chunk,
                    UkrainianRuleCatalog.PunctDoubleId,
                    [
                        SuggestedFix.Replace(span, $"{prevWord.Text} {nextWord.Text}", 0.85f),
                        SuggestedFix.Replace(span, $"{prevWord.Text}. {capitalizedNext}", 0.70f)
                    ],
                    confidence: 0.85f);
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
                // TYP-L03: Smart comma-period collision (",." or ".,") guided by next word's casing
                if ((token.Text == "," && next.Text == ".") || (token.Text == "." && next.Text == ","))
                {
                    Token? followingWord = tokens.GetNextSignificant(i + 1);
                    string primary = followingWord.IsCapitalized() ? "." : ",";
                    string secondary = primary == "." ? "," : ".";
                    Token[] chunk = [token, next];
                    var span = TextSpan.FromBounds(token.Span.Start, next.Span.End);
                    ReportFixes(
                        collector,
                        chunk,
                        UkrainianRuleCatalog.PunctDoubleId,
                        [SuggestedFix.Replace(span, primary, 0.90f), SuggestedFix.Replace(span, secondary, 0.72f)],
                        confidence: 0.90f);
                }
                else
                {
                    ReportReplacement(
                        collector,
                        [token, next],
                        UkrainianRuleCatalog.PunctDoubleId,
                        token.Text);
                }
            }
        }
    }

    private bool IsAbbreviationDot(IReadOnlyList<Token> tokens, int dotIndex)
    {
        Token? prev = dotIndex > 0 ? tokens[dotIndex - 1] : null;
        if (prev is not { Kind: TokenKind.Word })
            return false;

        if (prev.Text.Length == 1 && char.IsUpper(prev.Text[0]))
            return true;

        string lower = prev.NormalizedText;
        return _segmentationProfile.StructuralAbbreviations.Contains(lower) ||
               _segmentationProfile.TitleAbbreviations.Contains(lower) ||
               _segmentationProfile.UnitAbbreviations.Contains(lower);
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

            // TYP-L04: Stray comma/period immediately inside opening bracket ("(,приклад)" -> ", (приклад)")
            if (token.Text == "(" &&
                i > 0 &&
                tokens[i - 1].Kind == TokenKind.Whitespace &&
                i + 2 < tokens.Count &&
                tokens[i + 1].HasTrait(TokenTraits.AdjacentToPrevious) &&
                tokens[i + 1].Text is "," or ";" &&
                tokens[i + 2].Kind == TokenKind.Word)
            {
                ReportReplacement(
                    collector,
                    [tokens[i - 1], token, tokens[i + 1]],
                    UkrainianRuleCatalog.PunctSpaceBeforeId,
                    $"{tokens[i + 1].Text} (");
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

            // TYP-L06: Missing space after closing parenthesis or quote ("(приклад)текст" -> "(приклад) текст")
            if (i + 1 < tokens.Count &&
                tokens[i + 1].HasTrait(TokenTraits.AdjacentToPrevious) &&
                tokens[i + 1].Kind == TokenKind.Word)
            {
                ReportReplacement(
                    collector,
                    [token, tokens[i + 1]],
                    UkrainianRuleCatalog.PunctMissingSpaceAfterId,
                    $"{token.Text} {tokens[i + 1].Text}");
            }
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
