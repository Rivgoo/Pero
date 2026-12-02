using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Languages.Uk_UA.Components.Punctuation;

namespace Pero.Languages.Uk_UA.Rules.Punctuation;

/// <summary>
/// Post-spelling analyzer validating comma isolation of detached sentence constituents:
/// participial phrases (§ 158.I.13), gerundial phrases &amp; single gerunds (§ 158.I.15),
/// comparative phrases (§ 158.I.12), detached objects (§ 158.I.16), and clarifying phrases (§ 158.I.17).
/// </summary>
public sealed class DetachedConstituentPunctuationAnalyzer : BaseSentenceAnalyzer
{
    public override string Name => "DetachedConstituentPunctuation";
    public override AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctParticipialDetachmentId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctGerundialDetachmentId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctComparativeCommaId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctDetachedObjectOrClarifyingId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        if (!context.Document.Annotations.TryGetLayer<IUkClauseTopologyLayer>(out IUkClauseTopologyLayer? topology))
            return;

        IReadOnlyList<Token> tokens = sentence.Tokens;
        IReadOnlyList<PhraseIsland> islands = topology.GetSentenceIslands(sentence.SentenceIndex);

        for (int i = 0; i < islands.Count; i++)
        {
            PhraseIsland island = islands[i];
            if (island.IsSuppressedByException)
                continue;

            RuleId? ruleId = ResolveRuleId(island.Kind);
            if (ruleId is null)
                continue;

            Token startTok = tokens[island.StartTokenLocalIndex];
            Token endTok = tokens[island.EndTokenLocalIndex];
            if (collector.IsSpanClaimed(startTok.Span) || collector.IsSpanClaimed(endTok.Span))
                continue;

            Token? prevSig = FindPreviousSignificant(tokens, island.StartTokenLocalIndex - 1);
            Token? nextSig = FindNextSignificant(tokens, island.EndTokenLocalIndex + 1);

            if (island.Kind == PhraseIslandKind.ParticipialPostpositive &&
                (island.EndTokenLocalIndex - island.StartTokenLocalIndex < 2 ||
                 prevSig?.Text == "—" ||
                 IsPredicatePassiveWithoutFiniteVerb(sentence, tokens, topology, island)))
            {
                continue;
            }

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
                confidence: 0.90f);

            collector.Report(DiagnosticFactory.FromSpan(
                GetRule(ruleId.Value),
                visualSpan,
                context.Document.NormalizedText,
                [fix],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["phrase"] = startTok.Text },
                0.90f,
                Name));
        }
    }

    private static bool IsPredicatePassiveWithoutFiniteVerb(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        PhraseIsland island)
    {
        if (FindNextSignificant(tokens, island.EndTokenLocalIndex + 1) is { Kind: TokenKind.Word })
            return false;

        int clauseStartLocal = 0;
        for (int i = island.StartTokenLocalIndex - 1; i >= 0; i--)
        {
            if (tokens[i].Kind == TokenKind.Punctuation && tokens[i].Text is "—" or ";" or ":")
            {
                clauseStartLocal = i + 1;
                break;
            }
        }

        IReadOnlyList<PredicateNucleus> nuclei = topology.GetSentencePredicateNuclei(sentence.SentenceIndex);
        for (int i = 0; i < nuclei.Count; i++)
        {
            int nucLocal = nuclei[i].HeadTokenDocIndex - sentence.TokenStartIndex;
            if (nucLocal >= clauseStartLocal && nucLocal < island.StartTokenLocalIndex)
                return false;
        }

        return true;
    }

    private static RuleId? ResolveRuleId(PhraseIslandKind kind) => kind switch
    {
        PhraseIslandKind.ParticipialPostpositive or PhraseIslandKind.ParticipialPrepositive =>
            UkrainianRuleCatalog.PunctParticipialDetachmentId,
        PhraseIslandKind.GerundialPhrase or PhraseIslandKind.SingleGerund =>
            UkrainianRuleCatalog.PunctGerundialDetachmentId,
        PhraseIslandKind.ComparativePhrase =>
            UkrainianRuleCatalog.PunctComparativeCommaId,
        PhraseIslandKind.DetachedObject or PhraseIslandKind.ClarifyingPhrase =>
            UkrainianRuleCatalog.PunctDetachedObjectOrClarifyingId,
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
