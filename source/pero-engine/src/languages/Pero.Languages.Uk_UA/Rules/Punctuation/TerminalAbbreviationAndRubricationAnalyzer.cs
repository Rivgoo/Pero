using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Languages.Uk_UA.Components.Punctuation;

namespace Pero.Languages.Uk_UA.Rules.Punctuation;

/// <summary>
/// Paragraph-scoped post-spelling analyzer validating truncated vs contracted/metric abbreviation dots
/// (§ 155.2 + прим. 1–2), ellipsis combinations ?.. / !.. / ?!.. (§ 162.1 прим., § 166.2),
/// indirect vs direct question marks (§ 156.1), and rubrication list consistency (§ 168.1–4).
/// </summary>
public sealed class TerminalAbbreviationAndRubricationAnalyzer
    : BaseParagraphAnalyzer, IStructuralTokenRequirement
{
    private static readonly HashSet<string> _cognitiveReportingVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "питати", "запитати", "спитати", "цікавитися", "поцікавитися", "знати", "дізнатися", "розуміти"
    };

    public override string Name => "TerminalAbbreviationAndRubrication";
    public override AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;
    public ParagraphProjectionMode ProjectionMode => ParagraphProjectionMode.FullParagraphTokens;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctAbbreviationDotId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctEllipsisCombinationId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctIndirectQuestionMarkId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctRubricationConsistencyId)
    ];

    protected override void Execute(Paragraph paragraph, IAnalysisContext context, IDiagnosticCollector collector)
    {
        context.Document.Annotations.TryGetLayer<IUkClauseTopologyLayer>(out IUkClauseTopologyLayer? topology);

        ValidateAbbreviationDots(paragraph.Tokens, topology, collector);
        ValidateEllipsisCombinations(paragraph.Tokens, collector);

        for (int s = 0; s < paragraph.Sentences.Count; s++)
        {
            Sentence sentence = paragraph.Sentences[s];
            ValidateIndirectQuestionMark(sentence, topology, collector);
        }

        ValidateRubricationConsistency(paragraph, collector);
    }

    private void ValidateAbbreviationDots(
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer? topology,
        IDiagnosticCollector collector)
    {
        if (topology is null)
            return;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word || collector.IsSpanClaimed(tok.Span))
                continue;

            PunctuationTokenFlags flags = topology.GetTokenFlags(tok.DocumentIndex);
            Token? nextTok = i + 1 < tokens.Count ? tokens[i + 1] : null;
            bool hasDotAfter = nextTok is { Kind: TokenKind.Punctuation, Text: "." };

            // § 155.2 прим. 2а-б: NO dot after metric units ("5 кг. яблук") or contracted ("150 грн. 50 коп.")
            if ((flags & PunctuationTokenFlags.IsAbbrevNoDot) != 0 && hasDotAfter)
            {
                Token? prevNum = FindPreviousSignificant(tokens, i - 1);
                Token? afterDot = FindNextSignificant(tokens, i + 2);
                bool isFollowedByContinuation = afterDot is { Kind: TokenKind.Word or TokenKind.Number } &&
                                                char.IsLower(afterDot.Text[0]);

                if (prevNum is { Kind: TokenKind.Number } && isFollowedByContinuation && !collector.IsSpanClaimed(nextTok!.Span))
                {
                    ReportFixes(
                        collector,
                        nextTok,
                        UkrainianRuleCatalog.PunctAbbreviationDotId,
                        [SuggestedFix.Delete(nextTok.Span, "fix.delete_symbol", 0.94f)],
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = tok.Text },
                        0.94f);
                }

                continue;
            }

            // § 155.2: Required dot after truncated abbreviations ("5 тис грн", "проф Коваленко", "50 коп")
            if ((flags & PunctuationTokenFlags.IsAbbrevDotRequired) != 0 && !hasDotAfter)
            {
                Token? prevSig = FindPreviousSignificant(tokens, i - 1);
                Token? nextSig = FindNextSignificant(tokens, i + 1);
                bool hasNumOrProperContext = prevSig is { Kind: TokenKind.Number } ||
                                             (nextSig is { Kind: TokenKind.Word } && char.IsUpper(nextSig.Text[0]));

                if (hasNumOrProperContext)
                {
                    var (_, fix) = PunctuationFixFactory.InsertMarkAfter(tok, ".", 0.92f, "fix.insert");
                    ReportFixes(
                        collector,
                        tok,
                        UkrainianRuleCatalog.PunctAbbreviationDotId,
                        [fix],
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = tok.Text },
                        0.92f);
                }
            }
        }
    }

    private void ValidateEllipsisCombinations(IReadOnlyList<Token> tokens, IDiagnosticCollector collector)
    {
        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            Token first = tokens[i];
            Token second = tokens[i + 1];
            if (first.Kind != TokenKind.Punctuation || second.Kind != TokenKind.Punctuation)
                continue;

            // § 162.1 прим.: "?..." -> "?.." and "!..." -> "!.."
            if (first.Text is "?" or "!" or "?!" or "!?" &&
                second.Text is "..." or "…" &&
                !collector.IsSpanClaimed(second.Span))
            {
                var span = TextSpan.FromBounds(first.Span.Start, second.Span.End);
                ReportFixes(
                    collector,
                    [first, second],
                    UkrainianRuleCatalog.PunctEllipsisCombinationId,
                    [SuggestedFix.Replace(span, $"{first.Text}..", 0.93f, "fix.replace")],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = $"{first.Text}.." },
                    0.93f);
            }
        }
    }

    private void ValidateIndirectQuestionMark(
        Sentence sentence,
        IUkClauseTopologyLayer? topology,
        IDiagnosticCollector collector)
    {
        if (topology is null)
            return;

        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count == 0)
            return;

        Token? lastSig = FindPreviousSignificant(tokens, tokens.Count - 1);
        if (lastSig is not { Kind: TokenKind.Punctuation, Text: "?" } || collector.IsSpanClaimed(lastSig.Span))
            return;

        IReadOnlyList<ClauseSpan> clauses = topology.GetSentenceClauses(sentence.SentenceIndex);
        if (clauses.Count < 2 || clauses[0].Kind != ClauseKind.Main || clauses[1].Kind != ClauseKind.Subordinate)
            return;

        // § 156.1 прим. 1: Declarative main clause with cognitive/reporting verb + indirect question should end with "."
        Token? firstWord = FindNextWord(tokens, 0);
        if (firstWord is not null &&
            (topology.GetTokenFlags(firstWord.DocumentIndex) & PunctuationTokenFlags.IsInterrogativeWord) != 0)
        {
            return;
        }

        int predLocal = clauses[0].PredicateTokenLocalIndex;
        if ((uint)predLocal >= (uint)tokens.Count)
            return;

        string predNorm = tokens[predLocal].NormalizedText;
        if (_cognitiveReportingVerbs.Contains(predNorm) || predNorm.StartsWith("запит", StringComparison.Ordinal) || predNorm.StartsWith("пит", StringComparison.Ordinal))
        {
            ReportFixes(
                collector,
                lastSig,
                UkrainianRuleCatalog.PunctIndirectQuestionMarkId,
                [SuggestedFix.Replace(lastSig.Span, ".", 0.90f, "fix.replace")],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = "?" },
                0.90f);
        }
    }

    private void ValidateRubricationConsistency(Paragraph paragraph, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = paragraph.Tokens;
        for (int i = 0; i + 3 < tokens.Count; i++)
        {
            Token numOrLetter = tokens[i];
            if (numOrLetter.Kind is not (TokenKind.Number or TokenKind.Word) || numOrLetter.Text.Length > 2)
                continue;

            if (tokens[i + 1].Kind != TokenKind.Punctuation || tokens[i + 1].Text != ")")
                continue;

            bool atLineStart = i == 0 || tokens[i - 1].Kind == TokenKind.NewLine ||
                               (tokens[i - 1].Kind == TokenKind.Whitespace && i >= 2 && tokens[i - 2].Kind == TokenKind.NewLine);
            if (!atLineStart)
                continue;

            Token? firstItemWord = FindNextWord(tokens, i + 2);
            if (firstItemWord is null || firstItemWord.Text.Length == 0)
                continue;

            // § 168.1: Items introduced by "1)" or "а)" start with a lowercase letter unless proper noun
            if (char.IsUpper(firstItemWord.Text[0]) &&
                i + 2 < tokens.Count &&
                !collector.IsSpanClaimed(firstItemWord.Span) &&
                !IsLikelyProperNoun(firstItemWord))
            {
                string lowered = char.ToLowerInvariant(firstItemWord.Text[0]) + firstItemWord.Text[1..];
                ReportFixes(
                    collector,
                    firstItemWord,
                    UkrainianRuleCatalog.PunctRubricationConsistencyId,
                    [SuggestedFix.Replace(firstItemWord.Span, lowered, 0.86f, "fix.replace")],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = firstItemWord.Text },
                    0.86f);
            }
        }
    }

    private static bool IsLikelyProperNoun(Token word) =>
        word.Text.Length > 1 && word.HasTrait(TokenTraits.AllUpper);

    private static Token? FindPreviousSignificant(IReadOnlyList<Token> tokens, int from)
    {
        for (int i = from; i >= 0; i--)
        {
            if (tokens[i].IsSignificant)
                return tokens[i];
        }

        return null;
    }

    private static Token? FindNextSignificant(IReadOnlyList<Token> tokens, int from)
    {
        for (int i = from; i < tokens.Count; i++)
        {
            if (tokens[i].IsSignificant)
                return tokens[i];
        }

        return null;
    }

    private static Token? FindNextWord(IReadOnlyList<Token> tokens, int from)
    {
        for (int i = from; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == TokenKind.Word)
                return tokens[i];
        }

        return null;
    }
}
