using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Languages.Uk_UA.Components.Punctuation;

namespace Pero.Languages.Uk_UA.Rules.Punctuation;

/// <summary>
/// Post-spelling analyzer validating Ukrainian predicate dashes (§ 161.I.1–3),
/// colon/dash with generalizing words (§ 160.I, § 161.I.5), proper-pair &amp; word-range dashes
/// (§ 161.I.12–15), and unbalanced paired dashes (§ 161.I.6, I.10).
/// </summary>
public sealed class PredicateDashAndColonPunctuationAnalyzer : BaseSentenceAnalyzer
{
    private static readonly HashSet<string> _properPairTriggers = new(StringComparer.OrdinalIgnoreCase)
    {
        "закон", "гіпотеза", "теорема", "рівняння", "принцип", "ефект", "правило", "формула", "метод"
    };

    public override string Name => "PredicateDashAndColonPunctuation";
    public override AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctPredicateDashId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctGeneralizingColonOrDashId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctProperOrRangeDashId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctUnbalancedPairedDashId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        if (!context.Document.Annotations.TryGetLayer<IUkClauseTopologyLayer>(out IUkClauseTopologyLayer? topology))
            return;

        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count == 0)
            return;

        ValidatePredicateDashes(sentence, tokens, topology, collector);
        ValidateGeneralizingColonsAndDashes(sentence, tokens, topology, collector);
        ValidateProperPairDashes(tokens, collector);
        ValidateUnbalancedPairedDashes(tokens, collector);
    }

    private void ValidatePredicateDashes(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        IReadOnlyList<PredicateNucleus> nuclei = topology.GetSentencePredicateNuclei(sentence.SentenceIndex);
        if (HasAnyOovToken(tokens, topology))
            return;

        for (int i = 0; i < nuclei.Count; i++)
        {
            PredicateNucleus nuc = nuclei[i];
            if (nuc.Kind is not (PredicateNucleusKind.ZeroCopulaNominal or PredicateNucleusKind.ZeroCopulaInfinitive))
                continue;

            int subjLocal = nuc.SubjectTokenDocIndex - sentence.TokenStartIndex;
            if ((uint)subjLocal >= (uint)tokens.Count)
                continue;

            // § 161.I.3: Obligatory dash before це/оце/то/ото/ось/значить
            if (nuc.AuxiliaryTokenDocIndex >= 0)
            {
                int auxLocal = nuc.AuxiliaryTokenDocIndex - sentence.TokenStartIndex;
                if ((uint)auxLocal >= (uint)tokens.Count)
                    continue;

                Token auxTok = tokens[auxLocal];
                if (auxTok.Kind == TokenKind.Punctuation && auxTok.Text == "—")
                    continue;

                Token? prevSig = FindPreviousSignificant(tokens, auxLocal - 1);
                if (prevSig is not { Kind: TokenKind.Word } || collector.IsSpanClaimed(prevSig.Span))
                    continue;

                // Guard: personal pronoun subject without explicit cue or "Це наша хата" (§ 161.I.1 прим. 2/6)
                if (prevSig.NormalizedText is "це" or "оце" or "то")
                    continue;

                var (_, fix) = PunctuationFixFactory.InsertMarkAfter(prevSig, " —", 0.94f, "fix.replace");
                ReportFixes(
                    collector,
                    prevSig,
                    UkrainianRuleCatalog.PunctPredicateDashId,
                    [fix],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = prevSig.Text },
                    0.94f);
                continue;
            }

            // § 161.I.1–2: Unpunctuated zero-copula nominal/infinitive equation ("Київ столиця України.")
            Token subjTok = tokens[subjLocal];
            if (collector.IsSpanClaimed(subjTok.Span))
                continue;

            if ((topology.GetTokenFlags(subjTok.DocumentIndex) & PunctuationTokenFlags.IsPersonalPronoun) != 0)
                continue;

            if (subjTok.NormalizedText is "це" or "оце" or "то")
                continue;

            int predLocal = nuc.HeadTokenDocIndex - sentence.TokenStartIndex;
            if ((uint)predLocal >= (uint)tokens.Count || predLocal <= subjLocal)
                continue;

            // § 161.I.1 прим. 4: "не" before predicate (e.g. "Серце не камінь") without contrast
            if (HasNegationBetween(tokens, subjLocal + 1, predLocal - 1))
                continue;

            // § 161.I.2: Infinitive equation requires BOTH subject and predicate to be infinitives
            if (nuc.Kind == PredicateNucleusKind.ZeroCopulaInfinitive &&
                ((topology.GetTokenFlags(subjTok.DocumentIndex) & PunctuationTokenFlags.IsInfinitive) == 0 ||
                 (topology.GetTokenFlags(tokens[predLocal].DocumentIndex) & PunctuationTokenFlags.IsInfinitive) == 0))
            {
                continue;
            }

            // § 161.I.1: Require sentence-initial nominal subject with a predicate complement
            // (e.g., "Київ столиця України.") and no finite/predicative verbs in the sentence.
            if (nuc.Kind == PredicateNucleusKind.ZeroCopulaNominal &&
                (subjLocal != 0 ||
                 nuclei.Any(static n => n.Kind is PredicateNucleusKind.FiniteVerb or PredicateNucleusKind.PredicativeAdverb) ||
                 tokens[predLocal].HasTrait(TokenTraits.InvertedCase | TokenTraits.MixedCase) ||
                 (topology.GetTokenFlags(subjTok.DocumentIndex) & PunctuationTokenFlags.IsNumeral) != 0 ||
                 (topology.GetTokenFlags(tokens[predLocal].DocumentIndex) & PunctuationTokenFlags.IsPersonalPronoun) != 0 ||
                 !HasNominalComplementAfter(tokens, predLocal, topology)))
            {
                continue;
            }

            var (_, dashFix) = PunctuationFixFactory.InsertMarkAfter(subjTok, " —", 0.89f, "fix.replace");
            ReportFixes(
                collector,
                subjTok,
                UkrainianRuleCatalog.PunctPredicateDashId,
                [dashFix],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = subjTok.Text },
                0.89f);
        }
    }

    private void ValidateGeneralizingColonsAndDashes(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        IReadOnlyList<HomogeneousSeries> seriesList = topology.GetSentenceSeries(sentence.SentenceIndex);
        for (int i = 0; i < seriesList.Count; i++)
        {
            HomogeneousSeries series = seriesList[i];
            if (series.GeneralizingWordLocalIndex < 0)
                continue;

            int genIdx = series.GeneralizingWordLocalIndex;
            Token genTok = tokens[genIdx];

            if (series.GeneralizingWordPrecedes)
            {
                Token? nextSig = FindNextSignificant(tokens, genIdx + 1);
                if (nextSig is { Kind: TokenKind.Word } &&
                    (topology.GetTokenFlags(nextSig.DocumentIndex) & PunctuationTokenFlags.IsExplanatoryMarker) == 0 &&
                    !collector.IsSpanClaimed(genTok.Span))
                {
                    var (_, fix) = PunctuationFixFactory.InsertMarkAfter(genTok, ":", 0.91f, "fix.insert");
                    ReportFixes(
                        collector,
                        genTok,
                        UkrainianRuleCatalog.PunctGeneralizingColonOrDashId,
                        [fix],
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = genTok.Text },
                        0.91f);
                }
            }
            else if (series.MemberEndLocalIndices.Count > 0)
            {
                int lastMemberIdx = series.MemberEndLocalIndices[^1];
                Token lastMember = tokens[lastMemberIdx];
                Token? between = FindNextSignificant(tokens, lastMemberIdx + 1);

                if (between is { Kind: TokenKind.Word } &&
                    between.DocumentIndex == genTok.DocumentIndex &&
                    !collector.IsSpanClaimed(lastMember.Span))
                {
                    var (_, fix) = PunctuationFixFactory.InsertMarkAfter(lastMember, " —", 0.91f, "fix.replace");
                    ReportFixes(
                        collector,
                        lastMember,
                        UkrainianRuleCatalog.PunctGeneralizingColonOrDashId,
                        [fix],
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = lastMember.Text },
                        0.91f);
                }
            }
        }
    }

    private void ValidateProperPairDashes(IReadOnlyList<Token> tokens, IDiagnosticCollector collector)
    {
        for (int i = 0; i + 2 < tokens.Count; i++)
        {
            Token trigger = tokens[i];
            if (trigger.Kind != TokenKind.Word || !_properPairTriggers.Contains(trigger.NormalizedText))
                continue;

            int candidateIdx = FindNextWordIndex(tokens, i + 1);
            if (candidateIdx < 0)
                continue;

            Token compound = tokens[candidateIdx];
            int hyphenIdx = compound.Text.IndexOf('-');
            if (hyphenIdx <= 0 || hyphenIdx >= compound.Text.Length - 1)
                continue;

            string leftPart = compound.Text[..hyphenIdx];
            string rightPart = compound.Text[(hyphenIdx + 1)..];
            if (!char.IsUpper(leftPart[0]) || !char.IsUpper(rightPart[0]) || collector.IsSpanClaimed(compound.Span))
                continue;

            SuggestedFix fix = SuggestedFix.Replace(compound.Span, $"{leftPart} — {rightPart}", 0.90f, "fix.replace");
            ReportFixes(
                collector,
                compound,
                UkrainianRuleCatalog.PunctProperOrRangeDashId,
                [fix],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["phrase"] = compound.Text },
                0.90f);
        }
    }

    private void ValidateUnbalancedPairedDashes(IReadOnlyList<Token> tokens, IDiagnosticCollector collector)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Punctuation || tok.Text != "—")
                continue;

            // § 161.I.10 прим. 2: "— , звісно," -> comma directly after dash
            Token? nextSig = FindNextSignificant(tokens, i + 1);
            if (nextSig is { Kind: TokenKind.Punctuation, Text: "," } && !collector.IsSpanClaimed(nextSig.Span))
            {
                ReportFixes(
                    collector,
                    nextSig,
                    UkrainianRuleCatalog.PunctUnbalancedPairedDashId,
                    [SuggestedFix.Delete(nextSig.Span, "fix.delete_symbol", 0.93f)],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = "," },
                    0.93f);
            }
        }
    }

    private static bool HasNominalComplementAfter(
        IReadOnlyList<Token> tokens,
        int predLocal,
        IUkClauseTopologyLayer topology)
    {
        int nextIdx = FindNextWordIndex(tokens, predLocal + 1);
        if (nextIdx < 0)
            return false;

        Token next = tokens[nextIdx];
        if (next.HasTrait(TokenTraits.StartsUpper))
            return true;

        return (topology.GetTokenFlags(next.DocumentIndex) &
                (PunctuationTokenFlags.IsPredicativeAdverb | PunctuationTokenFlags.IsOovToken)) == 0 &&
               next.NormalizedText is not ("сьогодні" or "тут" or "там" or "зараз" or "тепер" or "вчора" or "завтра");
    }

    private static bool HasAnyOovToken(IReadOnlyList<Token> tokens, IUkClauseTopologyLayer topology)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == TokenKind.Word &&
                (topology.GetTokenFlags(tokens[i].DocumentIndex) & PunctuationTokenFlags.IsOovToken) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasNegationBetween(IReadOnlyList<Token> tokens, int from, int to)
    {
        for (int i = from; i <= to; i++)
        {
            if (tokens[i].Kind == TokenKind.Word && tokens[i].NormalizedText == "не")
                return true;
        }

        return false;
    }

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

    private static int FindNextWordIndex(IReadOnlyList<Token> tokens, int from)
    {
        for (int i = from; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == TokenKind.Word)
                return i;
        }

        return -1;
    }
}
