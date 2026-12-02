using Pero.Core.Document;

namespace Pero.Languages.Uk_UA.Components.Punctuation;

/// <summary>
/// Pass 5: Linear-time O(N) Stack-Based Clause Graph &amp; Embedded Clause Resolver.
/// Constructs hierarchical <see cref="ClauseSpan"/>s (<see cref="ClauseKind.Main"/>,
/// <see cref="ClauseKind.Coordinated"/>, <see cref="ClauseKind.Subordinate"/>, <see cref="ClauseKind.Asyndetic"/>),
/// closes embedded subordinate clauses when the main clause resumes with its predicate,
/// and detects shared leading adjuncts (§ 158.II.2 прим. 2а).
/// </summary>
internal sealed class ClauseGraphBuilder
{
    public List<ClauseSpan> BuildClauses(
        Sentence sentence,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<PredicateNucleus> nuclei,
        IReadOnlyList<PhraseIsland> islands)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count == 0)
            return [];

        int baseDocIdx = sentence.TokenStartIndex;
        var islandTokens = BuildIslandTokenSet(islands);
        var nucleusByLocal = MapNucleiToLocalIndices(nuclei, baseDocIdx, tokens.Count);
        bool sharedLeadingAdjunct = HasSharedLeadingAdjunct(tokens, flagsByToken, nuclei);

        var openStack = new Stack<OpenClauseFrame>(4);
        var completed = new List<ClauseSpan>(4);

        openStack.Push(new OpenClauseFrame(
            ClauseIndex: 0,
            Kind: ClauseKind.Main,
            StartLocal: 0,
            IntroducerLocal: -1,
            PredicateLocal: -1,
            SubjectLocal: -1,
            ParentClauseIndex: -1,
            HasSharedLeadingAdjunct: sharedLeadingAdjunct,
            ContainsOov: false));

        int nextClauseIdx = 1;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            int docIdx = tok.DocumentIndex;
            TokenDelimiterContext delimCtx = GetDelimiterContext(delimiterContextsByToken, docIdx);
            if (delimCtx.NestingDepth > 0 || delimCtx.IsProtectedAtom)
                continue;

            PunctuationTokenFlags flags = GetFlags(flagsByToken, docIdx);
            OpenClauseFrame top = openStack.Peek();

            if ((flags & PunctuationTokenFlags.IsOovToken) != 0)
            {
                openStack.Pop();
                top = top with { ContainsOov = true };
                openStack.Push(top);
            }

            if (nucleusByLocal.TryGetValue(i, out PredicateNucleus nuc))
            {
                // Embedded clause closing: if top is Subordinate (with a predicate or non-empty body)
                // and its parent Main clause has NO predicate yet, this nucleus resumes the Main clause!
                if (top.Kind == ClauseKind.Subordinate &&
                    top.PredicateLocal >= 0 &&
                    openStack.Count >= 2 &&
                    !nuc.SharesSubjectWithPrevious)
                {
                    OpenClauseFrame closedSub = openStack.Pop();
                    completed.Add(ToClauseSpan(closedSub, sentence.SentenceIndex, endLocal: i - 1));
                    top = openStack.Peek();
                }

                if (top.PredicateLocal < 0)
                {
                    int subjLocal = nuc.SubjectTokenDocIndex >= baseDocIdx
                        ? nuc.SubjectTokenDocIndex - baseDocIdx
                        : -1;
                    openStack.Pop();
                    openStack.Push(top with { PredicateLocal = i, SubjectLocal = subjLocal });
                }
                else if (!nuc.SharesSubjectWithPrevious &&
                         top.Kind == ClauseKind.Main &&
                         !IsPrecededBySubordOrAdversative(tokens, i, top.StartLocal, flagsByToken))
                {
                    // Asyndetic second predicate without conjunction
                    OpenClauseFrame closedMain = openStack.Pop();
                    completed.Add(ToClauseSpan(closedMain, sentence.SentenceIndex, endLocal: i - 1));

                    int subjLocal = nuc.SubjectTokenDocIndex >= baseDocIdx
                        ? nuc.SubjectTokenDocIndex - baseDocIdx
                        : -1;
                    openStack.Push(new OpenClauseFrame(
                        ClauseIndex: nextClauseIdx++,
                        Kind: ClauseKind.Asyndetic,
                        StartLocal: i,
                        IntroducerLocal: -1,
                        PredicateLocal: i,
                        SubjectLocal: subjLocal,
                        ParentClauseIndex: -1,
                        HasSharedLeadingAdjunct: sharedLeadingAdjunct,
                        ContainsOov: false));
                }

                continue;
            }

            if (islandTokens.Contains(i) || (flags & PunctuationTokenFlags.InsideNonCommaIdiom) != 0)
                continue;

            bool isComparativeSubord = (flags & PunctuationTokenFlags.IsComparativeConjunction) != 0;
            bool isSubord = (flags & PunctuationTokenFlags.InsideCompoundSubordinator) != 0 ||
                            ((flags & PunctuationTokenFlags.IsSubordinatingConjunction) != 0 &&
                             (!isComparativeSubord || HasDistinctUpcomingNucleus(nuclei, baseDocIdx, i))) ||
                            ((flags & PunctuationTokenFlags.IsRelativeConnective) != 0 &&
                             HasDistinctUpcomingNucleus(nuclei, baseDocIdx, i));
            bool isAdversative = !isSubord && (flags & PunctuationTokenFlags.IsCoordinatingAdversative) != 0;
            bool isCoordinating = !isSubord && !isAdversative &&
                                  (flags & (PunctuationTokenFlags.IsCoordinatingCopulative | PunctuationTokenFlags.IsCoordinatingDisjunctive)) != 0 &&
                                  HasDistinctUpcomingNucleus(nuclei, baseDocIdx, i);

            if (!isSubord && !isAdversative && !isCoordinating)
                continue;

            if (i <= top.StartLocal)
                continue;

            if (isSubord)
            {
                // Push embedded Subordinate clause onto stack; keep parent open if parent still lacks a predicate!
                if (top.PredicateLocal >= 0)
                {
                    OpenClauseFrame closed = openStack.Pop();
                    completed.Add(ToClauseSpan(closed, sentence.SentenceIndex, endLocal: i - 1));
                }

                int parentIdx = openStack.Count > 0 ? openStack.Peek().ClauseIndex : -1;
                openStack.Push(new OpenClauseFrame(
                    ClauseIndex: nextClauseIdx++,
                    Kind: ClauseKind.Subordinate,
                    StartLocal: i,
                    IntroducerLocal: i,
                    PredicateLocal: -1,
                    SubjectLocal: -1,
                    ParentClauseIndex: parentIdx,
                    HasSharedLeadingAdjunct: false,
                    ContainsOov: false));
            }
            else
            {
                while (openStack.Count > 1)
                {
                    OpenClauseFrame nested = openStack.Pop();
                    completed.Add(ToClauseSpan(nested, sentence.SentenceIndex, endLocal: i - 1));
                }

                OpenClauseFrame prevTop = openStack.Pop();
                completed.Add(ToClauseSpan(prevTop, sentence.SentenceIndex, endLocal: i - 1));

                openStack.Push(new OpenClauseFrame(
                    ClauseIndex: nextClauseIdx++,
                    Kind: ClauseKind.Coordinated,
                    StartLocal: i,
                    IntroducerLocal: i,
                    PredicateLocal: -1,
                    SubjectLocal: -1,
                    ParentClauseIndex: -1,
                    HasSharedLeadingAdjunct: sharedLeadingAdjunct,
                    ContainsOov: false));
            }
        }

        int lastLocal = tokens.Count - 1;
        while (openStack.Count > 0)
        {
            OpenClauseFrame remaining = openStack.Pop();
            completed.Add(ToClauseSpan(remaining, sentence.SentenceIndex, endLocal: lastLocal));
        }

        completed.Sort(static (a, b) => a.ClauseIndex.CompareTo(b.ClauseIndex));
        return completed;
    }

    private static Dictionary<int, PredicateNucleus> MapNucleiToLocalIndices(
        IReadOnlyList<PredicateNucleus> nuclei,
        int baseDocIdx,
        int tokenCount)
    {
        var map = new Dictionary<int, PredicateNucleus>(nuclei.Count);
        for (int i = 0; i < nuclei.Count; i++)
        {
            int local = nuclei[i].HeadTokenDocIndex - baseDocIdx;
            if ((uint)local < (uint)tokenCount)
                map[local] = nuclei[i];
        }

        return map;
    }

    private static HashSet<int> BuildIslandTokenSet(IReadOnlyList<PhraseIsland> islands)
    {
        var set = new HashSet<int>();
        for (int i = 0; i < islands.Count; i++)
        {
            for (int k = islands[i].StartTokenLocalIndex; k <= islands[i].EndTokenLocalIndex; k++)
                set.Add(k);
        }

        return set;
    }

    private static bool HasSharedLeadingAdjunct(
        IReadOnlyList<Token> tokens,
        PunctuationTokenFlags[] flagsByToken,
        IReadOnlyList<PredicateNucleus> nuclei)
    {
        if (nuclei.Count < 2)
            return false;

        int firstWord = -1;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == TokenKind.Word)
            {
                firstWord = i;
                break;
            }
        }

        if (firstWord < 0)
            return false;

        PunctuationTokenFlags flags = GetFlags(flagsByToken, tokens[firstWord].DocumentIndex);
        return (flags & (PunctuationTokenFlags.IsParentheticalStrict | PunctuationTokenFlags.InsideMultiWordParenthetical)) != 0;
    }

    private static bool HasDistinctUpcomingNucleus(
        IReadOnlyList<PredicateNucleus> nuclei,
        int baseDocIdx,
        int conjLocalIdx)
    {
        for (int i = 0; i < nuclei.Count; i++)
        {
            int nucLocal = nuclei[i].HeadTokenDocIndex - baseDocIdx;
            if (nucLocal > conjLocalIdx)
                return !nuclei[i].SharesSubjectWithPrevious;
        }

        return false;
    }

    private static bool IsPrecededBySubordOrAdversative(
        IReadOnlyList<Token> tokens,
        int nucLocal,
        int clauseStartLocal,
        PunctuationTokenFlags[] flagsByToken)
    {
        for (int i = nucLocal - 1; i >= clauseStartLocal; i--)
        {
            if (tokens[i].Kind != TokenKind.Word)
                continue;

            PunctuationTokenFlags f = GetFlags(flagsByToken, tokens[i].DocumentIndex);
            if ((f & (PunctuationTokenFlags.IsSubordinatingConjunction |
                      PunctuationTokenFlags.IsCoordinatingAdversative |
                      PunctuationTokenFlags.IsCoordinatingCopulative |
                      PunctuationTokenFlags.IsCoordinatingDisjunctive)) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private static ClauseSpan ToClauseSpan(OpenClauseFrame frame, int sentenceIndex, int endLocal) =>
        new(
            frame.ClauseIndex,
            sentenceIndex,
            frame.Kind,
            frame.StartLocal,
            Math.Max(frame.StartLocal, endLocal),
            frame.IntroducerLocal,
            frame.PredicateLocal,
            frame.SubjectLocal,
            frame.ParentClauseIndex,
            frame.HasSharedLeadingAdjunct,
            frame.ContainsOov);

    private static PunctuationTokenFlags GetFlags(PunctuationTokenFlags[] flagsByToken, int docIdx) =>
        (uint)docIdx < (uint)flagsByToken.Length ? flagsByToken[docIdx] : PunctuationTokenFlags.None;

    private static TokenDelimiterContext GetDelimiterContext(TokenDelimiterContext[] contextsByToken, int docIdx) =>
        (uint)docIdx < (uint)contextsByToken.Length ? contextsByToken[docIdx] : default;

    private readonly record struct OpenClauseFrame(
        int ClauseIndex,
        ClauseKind Kind,
        int StartLocal,
        int IntroducerLocal,
        int PredicateLocal,
        int SubjectLocal,
        int ParentClauseIndex,
        bool HasSharedLeadingAdjunct,
        bool ContainsOov);
}
