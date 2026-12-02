using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Languages.Uk_UA.Components.Punctuation;

namespace Pero.Languages.Uk_UA.Rules.Punctuation;

/// <summary>
/// Post-spelling analyzer validating comma isolation of strict and Tier-P3 disambiguated parentheticals
/// (§ 158.I.11), fused conjunction+parenthetical pairs (§ 158.I.11 прим. 2), vocatives (§ 158.I.8),
/// interjections &amp; response particles (§ 158.I.9–10), and deleting erroneous commas after false-friend
/// non-parenthetical particles ("навіть,", "майже,", "принаймні,", "адже,").
/// </summary>
public sealed class ParentheticalVocativeAndInterjectionAnalyzer(UkPunctuationContextScorer contextScorer)
    : BaseSentenceAnalyzer
{
    private readonly UkPunctuationContextScorer _contextScorer =
        contextScorer ?? throw new ArgumentNullException(nameof(contextScorer));

    public override string Name => "ParentheticalVocativeAndInterjection";
    public override AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctParentheticalCommaId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctFalseParentheticalCommaId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctFusedParentheticalCommaId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctVocativeCommaId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctInterjectionOrResponseCommaId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        if (!context.Document.Annotations.TryGetLayer<IUkClauseTopologyLayer>(out IUkClauseTopologyLayer? topology))
            return;

        IReadOnlyList<Token> tokens = sentence.Tokens;
        IReadOnlyList<PhraseIsland> islands = topology.GetSentenceIslands(sentence.SentenceIndex);

        ValidatePhraseIslands(sentence, tokens, islands, topology, context, collector);
        DeleteFalseFriendCommas(tokens, topology, collector);
        DeleteFusedConjunctionCommas(tokens, topology, collector);
    }

    private void ValidatePhraseIslands(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        IReadOnlyList<PhraseIsland> islands,
        IUkClauseTopologyLayer topology,
        IAnalysisContext context,
        IDiagnosticCollector collector)
    {
        for (int i = 0; i < islands.Count; i++)
        {
            PhraseIsland island = islands[i];
            if (island.IsSuppressedByException)
                continue;

            if (island.Kind == PhraseIslandKind.ParentheticalAmbiguous &&
                _contextScorer.EvaluateAmbiguousParenthetical(sentence, island.HeadTokenLocalIndex, topology) != ParentheticalDecision.RequireCommas)
            {
                continue;
            }

            RuleId? ruleId = ResolveIslandRuleId(island.Kind);
            if (ruleId is null)
                continue;

            Token startTok = tokens[island.StartTokenLocalIndex];
            Token endTok = tokens[island.EndTokenLocalIndex];
            if (collector.IsSpanClaimed(startTok.Span))
                continue;

            Token? prevSig = FindPreviousSignificant(tokens, island.StartTokenLocalIndex - 1);
            Token? nextSig = FindNextSignificant(tokens, island.EndTokenLocalIndex + 1);

            bool hasLeftBoundary = prevSig is null || (prevSig.Kind == TokenKind.Punctuation && prevSig.Text is "," or "—" or "(" or "«" or ":" or ";");
            bool hasRightBoundary = nextSig is null || (nextSig.Kind == TokenKind.Punctuation && nextSig.Text is "," or "." or "!" or "?" or "…" or "—" or ")" or "»" or ";");

            bool needsLeft = island.RequiresLeftBoundary && !hasLeftBoundary && prevSig is { Kind: TokenKind.Word };
            bool needsRight = island.RequiresRightBoundary && !hasRightBoundary;

            if (!needsLeft && !needsRight)
                continue;

            var (visualSpan, fix) = PunctuationFixFactory.WrapIslandWithCommas(
                prevSig,
                startTok,
                endTok,
                needsLeft,
                needsRight,
                confidence: 0.92f);

            collector.Report(DiagnosticFactory.FromSpan(
                GetRule(ruleId.Value),
                visualSpan,
                context.Document.NormalizedText,
                [fix],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["phrase"] = startTok.Text },
                0.92f,
                Name));
        }
    }

    private void DeleteFalseFriendCommas(
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            if ((topology.GetTokenFlags(tok.DocumentIndex) & PunctuationTokenFlags.IsNonParentheticalFalseFriend) == 0)
                continue;

            Token? nextSig = FindNextSignificant(tokens, i + 1);
            if (nextSig is { Kind: TokenKind.Punctuation, Text: "," } && !collector.IsSpanClaimed(nextSig.Span))
            {
                ReportFixes(
                    collector,
                    nextSig,
                    UkrainianRuleCatalog.PunctFalseParentheticalCommaId,
                    [SuggestedFix.Delete(nextSig.Span, "fix.delete_symbol", 0.90f)],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = tok.Text },
                    0.90f);
            }
        }
    }

    private void DeleteFusedConjunctionCommas(
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word || tok.NormalizedText is not ("а" or "і" or "й"))
                continue;

            Token? nextSig = FindNextSignificant(tokens, i + 1);
            if (nextSig is not { Kind: TokenKind.Punctuation, Text: "," } || collector.IsSpanClaimed(nextSig.Span))
                continue;

            Token? afterComma = FindNextSignificant(tokens, i + 2);
            if (afterComma is { Kind: TokenKind.Word } &&
                afterComma.NormalizedText is "втім" or "отже" or "власне" or "справді" or "значить" or "може")
            {
                ReportFixes(
                    collector,
                    nextSig,
                    UkrainianRuleCatalog.PunctFusedParentheticalCommaId,
                    [SuggestedFix.Delete(nextSig.Span, "fix.delete_symbol", 0.92f)],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["phrase"] = $"{tok.Text} {afterComma.Text}" },
                    0.92f);
            }
        }
    }

    private static RuleId? ResolveIslandRuleId(PhraseIslandKind kind) => kind switch
    {
        PhraseIslandKind.ParentheticalStrict or PhraseIslandKind.ParentheticalAmbiguous =>
            UkrainianRuleCatalog.PunctParentheticalCommaId,
        PhraseIslandKind.VocativePhrase =>
            UkrainianRuleCatalog.PunctVocativeCommaId,
        PhraseIslandKind.Interjection or PhraseIslandKind.AffirmativeNegativeParticle =>
            UkrainianRuleCatalog.PunctInterjectionOrResponseCommaId,
        _ => null
    };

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
}
