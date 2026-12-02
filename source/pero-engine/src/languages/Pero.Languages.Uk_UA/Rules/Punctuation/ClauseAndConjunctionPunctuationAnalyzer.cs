using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Languages.Uk_UA.Components.Punctuation;

namespace Pero.Languages.Uk_UA.Rules.Punctuation;

/// <summary>
/// Post-spelling analyzer validating clause boundaries, adversative &amp; subordinating conjunctions
/// (§ 158.I.3, § 158.II.1–4), embedded subordinate closing commas, compound subordinators (§ 158.II.3 прим. 8),
/// conjunction stacking (§ 158.II.3 прим. 9), homogeneous series (§ 158.I.1–2), paired conjunctions (§ 158.I.5),
/// and non-comma idiom immunity (§ 158.I.2 прим. 4–5, § 158.II.3 прим. 4).
/// </summary>
public sealed class ClauseAndConjunctionPunctuationAnalyzer : BaseSentenceAnalyzer
{
    public override string Name => "ClauseAndConjunctionPunctuation";
    public override AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctCommaBeforeAdversativeId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctCommaBeforeSubordinateId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctEmbeddedClauseCloseCommaId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctCompoundSubordinatorCommaId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctCommaConjunctionCollisionId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctHomogeneousCommaId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctPairedConjunctionCommaId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctForbiddenCommaIdiomId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        if (!context.Document.Annotations.TryGetLayer<IUkClauseTopologyLayer>(out IUkClauseTopologyLayer? topology))
            return;

        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count == 0)
            return;

        ValidateForbiddenCommaIdioms(sentence, tokens, topology, collector);
        ValidateCompoundSubordinators(sentence, tokens, topology, collector);
        ValidateConjunctionStacking(tokens, topology, collector);
        ValidateClauses(sentence, tokens, topology, collector);
        ValidateHomogeneousSeries(sentence, tokens, topology, collector);
        ValidatePairedConjunctions(tokens, topology, collector);
    }

    private void ValidateForbiddenCommaIdioms(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        IReadOnlyList<MweMatch> matches = topology.GetSentenceMweMatches(sentence.SentenceIndex);
        for (int i = 0; i < matches.Count; i++)
        {
            MweMatch match = matches[i];
            if (match.Kind != MweKind.NonCommaIdiom || match.InternalCommaDocIndex < 0)
                continue;

            int commaLocal = match.InternalCommaDocIndex - sentence.TokenStartIndex;
            if ((uint)commaLocal >= (uint)tokens.Count)
                continue;

            Token comma = tokens[commaLocal];
            if (comma.Kind != TokenKind.Punctuation || comma.Text != "," || collector.IsSpanClaimed(comma.Span))
                continue;

            PunctuationFixFactory.DeletePunctuationToken(comma, 0.93f);
            ReportFixes(
                collector,
                comma,
                UkrainianRuleCatalog.PunctForbiddenCommaIdiomId,
                [SuggestedFix.Delete(comma.Span, "fix.delete_symbol", 0.93f)],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["phrase"] = match.CanonicalPatternId },
                0.93f);
        }
    }

    private void ValidateCompoundSubordinators(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        IReadOnlyList<MweMatch> matches = topology.GetSentenceMweMatches(sentence.SentenceIndex);
        for (int i = 0; i < matches.Count; i++)
        {
            MweMatch match = matches[i];
            if (match.Kind != MweKind.CompoundSubordinator)
                continue;

            int startLocal = match.StartTokenDocIndex - sentence.TokenStartIndex;
            if ((uint)startLocal >= (uint)tokens.Count)
                continue;

            Token? prevSig = FindPreviousSignificant(tokens, startLocal - 1);
            if (prevSig is null)
                continue;

            bool hasCommaBefore = prevSig.Kind == TokenKind.Punctuation && prevSig.Text is "," or ";" or "—" or ":";
            bool hasInternalComma = match.InternalCommaDocIndex >= 0;

            if (hasCommaBefore && hasInternalComma)
            {
                int commaLocal = match.InternalCommaDocIndex - sentence.TokenStartIndex;
                if ((uint)commaLocal < (uint)tokens.Count && !collector.IsSpanClaimed(tokens[commaLocal].Span))
                {
                    Token internalComma = tokens[commaLocal];
                    ReportFixes(
                        collector,
                        internalComma,
                        UkrainianRuleCatalog.PunctCompoundSubordinatorCommaId,
                        [SuggestedFix.Delete(internalComma.Span, "fix.delete_symbol", 0.94f)],
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["conjunction"] = match.CanonicalPatternId },
                        0.94f);
                }
            }
            else if (!hasCommaBefore && !hasInternalComma && prevSig.Kind == TokenKind.Word && !collector.IsSpanClaimed(prevSig.Span))
            {
                if (prevSig.NormalizedText is "не" or "і" or "й")
                    continue;

                var (_, fix) = PunctuationFixFactory.InsertCommaAfter(prevSig, 0.92f);
                ReportFixes(
                    collector,
                    prevSig,
                    UkrainianRuleCatalog.PunctCompoundSubordinatorCommaId,
                    [fix],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["conjunction"] = match.CanonicalPatternId },
                    0.92f);
            }
        }
    }

    private void ValidateConjunctionStacking(
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != TokenKind.Word)
                continue;

            PunctuationTokenFlags f1 = topology.GetTokenFlags(tokens[i].DocumentIndex);
            if ((f1 & PunctuationTokenFlags.InsideCompoundSubordinator) != 0)
                continue;

            bool firstIsCoordOrSubord = (f1 & (PunctuationTokenFlags.IsCoordinatingCopulative |
                                              PunctuationTokenFlags.IsCoordinatingAdversative |
                                              PunctuationTokenFlags.IsSubordinatingConjunction)) != 0;
            if (!firstIsCoordOrSubord)
                continue;

            Token? nextSig = FindNextSignificant(tokens, i + 1);
            bool hasCommaBetween = nextSig is { Kind: TokenKind.Punctuation, Text: "," };
            int secondWordIdx = hasCommaBetween
                ? FindNextWordIndex(tokens, i + 2)
                : FindNextWordIndex(tokens, i + 1);

            if (secondWordIdx < 0)
                continue;

            PunctuationTokenFlags f2 = topology.GetTokenFlags(tokens[secondWordIdx].DocumentIndex);
            if ((f2 & PunctuationTokenFlags.IsSubordinatingConjunction) == 0 ||
                (f2 & PunctuationTokenFlags.InsideNonCommaIdiom) != 0)
            {
                continue;
            }

            bool hasCorrelativeToOrTak = HasUpcomingCorrelativeToOrTak(tokens, secondWordIdx + 1);
            bool firstIsAdversative = (f1 & PunctuationTokenFlags.IsCoordinatingAdversative) != 0;

            if (hasCommaBetween && (firstIsAdversative || hasCorrelativeToOrTak) && !collector.IsSpanClaimed(nextSig!.Span))
            {
                ReportFixes(
                    collector,
                    nextSig,
                    UkrainianRuleCatalog.PunctCommaConjunctionCollisionId,
                    [SuggestedFix.Delete(nextSig.Span, "fix.delete_symbol", 0.92f)],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["conjunction"] = tokens[i].Text },
                    0.92f);
            }
            else if (!hasCommaBetween && !firstIsAdversative && !hasCorrelativeToOrTak && !collector.IsSpanClaimed(tokens[i].Span))
            {
                var (_, fix) = PunctuationFixFactory.InsertCommaAfter(tokens[i], 0.89f);
                ReportFixes(
                    collector,
                    tokens[i],
                    UkrainianRuleCatalog.PunctCommaConjunctionCollisionId,
                    [fix],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["conjunction"] = tokens[i].Text },
                    0.89f);
            }
        }
    }

    private void ValidateClauses(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        IReadOnlyList<ClauseSpan> clauses = topology.GetSentenceClauses(sentence.SentenceIndex);
        if (clauses.Count <= 1)
            return;

        for (int c = 1; c < clauses.Count; c++)
        {
            ClauseSpan clause = clauses[c];
            if (clause.ContainsOovToken)
                continue;

            ValidateClauseOpeningComma(tokens, clause, topology, collector);
            ValidateEmbeddedClauseClosingComma(tokens, clause, collector);
        }
    }

    private void ValidateClauseOpeningComma(
        IReadOnlyList<Token> tokens,
        ClauseSpan clause,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        if (clause.IntroducerTokenLocalIndex <= 0)
            return;

        int introIdx = clause.IntroducerTokenLocalIndex;
        Token introTok = tokens[introIdx];
        if (collector.IsSpanClaimed(introTok.Span))
            return;

        PunctuationTokenFlags flags = topology.GetTokenFlags(introTok.DocumentIndex);
        if ((flags & PunctuationTokenFlags.InsideNonCommaIdiom) != 0)
            return;

        Token? prevSig = FindPreviousSignificant(tokens, introIdx - 1);
        if (prevSig is null || prevSig.Kind != TokenKind.Word)
            return;

        if ((flags & PunctuationTokenFlags.IsCoordinatingAdversative) != 0)
        {
            var (_, fix) = PunctuationFixFactory.InsertCommaAfter(prevSig, 0.94f);
            ReportFixes(
                collector,
                prevSig,
                UkrainianRuleCatalog.PunctCommaBeforeAdversativeId,
                [fix],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["conjunction"] = introTok.Text },
                0.94f);
            return;
        }

        if ((flags & (PunctuationTokenFlags.IsSubordinatingConjunction | PunctuationTokenFlags.IsRelativeConnective)) != 0 &&
            (flags & PunctuationTokenFlags.InsideCompoundSubordinator) == 0)
        {
            if (prevSig.NormalizedText is "не" or "і" or "й" or "а" or "але" or "чи" or "або" or
                "адже" or "тобто" or "отже" or "тому" or "так" or "тепер" or "зараз" or
                "при" or "після" or "до" or "без" or "для" or "про" or "на" or "у" or "в" or
                "з" or "із" or "за" or "від" or "перед" or "під" or "над" or "між" or "через")
            {
                return;
            }

            PunctuationTokenFlags prevFlags = topology.GetTokenFlags(prevSig.DocumentIndex);
            if ((prevFlags & (PunctuationTokenFlags.IsSubordinatingConjunction |
                              PunctuationTokenFlags.IsCoordinatingAdversative |
                              PunctuationTokenFlags.IsParentheticalStrict)) != 0)
            {
                return;
            }

            if ((flags & PunctuationTokenFlags.IsRelativeConnective) != 0 &&
                (introTok.NormalizedText is "чому" or "як" ||
                 (prevFlags & (PunctuationTokenFlags.IsRelativeConnective | PunctuationTokenFlags.IsPersonalPronoun)) != 0 ||
                 IsPrecededByPrepositionalPhrase(tokens, introIdx)))
            {
                return;
            }

            var (_, fix) = PunctuationFixFactory.InsertCommaAfter(prevSig, 0.91f);
            ReportFixes(
                collector,
                prevSig,
                UkrainianRuleCatalog.PunctCommaBeforeSubordinateId,
                [fix],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["conjunction"] = introTok.Text },
                0.91f);
        }
    }

    private void ValidateEmbeddedClauseClosingComma(
        IReadOnlyList<Token> tokens,
        ClauseSpan clause,
        IDiagnosticCollector collector)
    {
        if (clause.Kind != ClauseKind.Subordinate ||
            clause.ParentClauseIndex < 0 ||
            clause.PredicateTokenLocalIndex < 0)
        {
            return;
        }

        Token? lastSig = FindPreviousSignificant(tokens, clause.EndTokenLocalIndex);
        if (lastSig is null || lastSig.Kind != TokenKind.Word || collector.IsSpanClaimed(lastSig.Span))
            return;

        if (lastSig.NormalizedText is "не" or "ні" or "і" or "й" or "а" or "але" or "чи" or "або")
            return;

        // If a comma already appears between the subordinate predicate and end of clause, it was already closed.
        for (int k = clause.PredicateTokenLocalIndex + 1; k <= clause.EndTokenLocalIndex; k++)
        {
            if (tokens[k].Kind == TokenKind.Punctuation && tokens[k].Text == ",")
                return;
        }

        Token? after = FindNextSignificant(tokens, clause.EndTokenLocalIndex + 1);
        if (after is null || after.Kind != TokenKind.Word)
            return;

        var (_, fix) = PunctuationFixFactory.InsertCommaAfter(lastSig, 0.90f);
        ReportFixes(
            collector,
            lastSig,
            UkrainianRuleCatalog.PunctEmbeddedClauseCloseCommaId,
            [fix],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = lastSig.Text },
            0.90f);
    }

    private void ValidateHomogeneousSeries(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        IReadOnlyList<HomogeneousSeries> seriesList = topology.GetSentenceSeries(sentence.SentenceIndex);
        for (int s = 0; s < seriesList.Count; s++)
        {
            HomogeneousSeries series = seriesList[s];
            if (!series.HasRepeatedConjunction || series.RepeatedConjunctionText is null)
                continue;

            for (int m = 1; m < series.MemberStartLocalIndices.Count; m++)
            {
                int memberIdx = series.MemberStartLocalIndices[m];
                int conjIdx = FindPrecedingConjunction(tokens, memberIdx, series.RepeatedConjunctionText);
                if (conjIdx <= 0)
                    continue;

                Token? prevSig = FindPreviousSignificant(tokens, conjIdx - 1);
                if (prevSig is { Kind: TokenKind.Word } && !collector.IsSpanClaimed(prevSig.Span))
                {
                    var (_, fix) = PunctuationFixFactory.InsertCommaAfter(prevSig, 0.91f);
                    ReportFixes(
                        collector,
                        prevSig,
                        UkrainianRuleCatalog.PunctHomogeneousCommaId,
                        [fix],
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["conjunction"] = series.RepeatedConjunctionText },
                        0.91f);
                }
            }
        }
    }

    private void ValidatePairedConjunctions(
        IReadOnlyList<Token> tokens,
        IUkClauseTopologyLayer topology,
        IDiagnosticCollector collector)
    {
        string? openingKind = null;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != TokenKind.Word)
                continue;

            PunctuationTokenFlags f = topology.GetTokenFlags(tokens[i].DocumentIndex);
            if ((f & PunctuationTokenFlags.InsidePairedConjOpening) != 0 && openingKind is null)
            {
                openingKind = tokens[i].NormalizedText;
                continue;
            }

            if (openingKind is null || (f & PunctuationTokenFlags.InsidePairedConjClosing) == 0)
                continue;

            if (!IsMatchingPairedClosing(openingKind, tokens[i].NormalizedText))
                continue;

            openingKind = null;
            Token? prevSig = FindPreviousSignificant(tokens, i - 1);
            if (prevSig is { Kind: TokenKind.Word } && !collector.IsSpanClaimed(prevSig.Span))
            {
                var (_, fix) = PunctuationFixFactory.InsertCommaAfter(prevSig, 0.92f);
                ReportFixes(
                    collector,
                    prevSig,
                    UkrainianRuleCatalog.PunctPairedConjunctionCommaId,
                    [fix],
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["conjunction"] = tokens[i].Text },
                    0.92f);
            }
        }
    }

    private static bool IsMatchingPairedClosing(string openingWord, string closingWord) => openingWord switch
    {
        "як" => closingWord is "так",
        "не" => closingWord is "а" or "але" or "скільки" or "як",
        "хоч" => closingWord is "але" or "та",
        "якщо" => closingWord is "то",
        _ => false
    };

    private static bool IsPrecededByPrepositionalPhrase(IReadOnlyList<Token> tokens, int introIdx)
    {
        int wordsBack = 0;
        for (int i = introIdx - 1; i >= 0 && wordsBack < 3; i--)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;
            if (tokens[i].Kind == TokenKind.Punctuation)
                return false;
            if (tokens[i].Kind == TokenKind.Word)
            {
                wordsBack++;
                if (tokens[i].NormalizedText is "при" or "після" or "до" or "без" or "для" or "про" or "на" or "у" or "в" or "з" or "із")
                    return true;
            }
        }

        return false;
    }

    private static bool HasUpcomingCorrelativeToOrTak(IReadOnlyList<Token> tokens, int from)
    {
        for (int i = from; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == TokenKind.Word && tokens[i].NormalizedText is "то" or "так")
            {
                Token? prev = FindPreviousSignificant(tokens, i - 1);
                if (prev is { Kind: TokenKind.Punctuation, Text: "," })
                    return true;
            }
        }

        return false;
    }

    private static int FindPrecedingConjunction(IReadOnlyList<Token> tokens, int memberIdx, string conjText)
    {
        for (int i = memberIdx - 1; i >= 0; i--)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;
            if (tokens[i].Kind == TokenKind.Word && string.Equals(tokens[i].NormalizedText, conjText, StringComparison.Ordinal))
                return i;
            break;
        }

        return -1;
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
