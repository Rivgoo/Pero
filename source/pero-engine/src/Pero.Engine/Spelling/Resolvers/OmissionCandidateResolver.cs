using System.Buffers;
using Pero.Core.Morphology;
using Pero.Engine.Data.Fst;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Penalty;

namespace Pero.Engine.Spelling.Resolvers;

/// <summary>
/// Constrained subsequence FST automaton resolver recovering 1-to-3 omitted characters
/// (TYP-A01..TYP-A04, TYP-C08, TYP-H15, TYP-H16) plus an optional phonetic/neighbor substitution fallback
/// directly from the already-loaded <see cref="FstMorphologicalLexicon{TTag}"/> with zero extra RAM overhead.
/// </summary>
public sealed class OmissionCandidateResolver<TTag>(
    FstMorphologicalLexicon<TTag> lexicon,
    SafePenaltyMatrix penaltyMatrix)
    where TTag : MorphologicalTag
{
    private const int MinWordLength = 3;
    private const int MaxWordLength = 28;
    private const int MaxDepthBuffer = 36;
    private const int PureOmissionNodeBudget = 1_500;
    private const int RelaxedSubNodeBudget = 1_200;
    private const float MaxRelaxedSubStepCost = 0.39f;
    private const float SingleOmissionSkipPass2Threshold = 0.63f;
    private const float MaxAllowedOmissionCost = 1.65f;
    private const float GeminationOmissionCost = 0.22f;

    private static readonly SearchValues<char> _ukVowels = SearchValues.Create("аеєиіїоуюя");

    private readonly FstMorphologicalLexicon<TTag> _lexicon = lexicon ?? throw new ArgumentNullException(nameof(lexicon));
    private readonly SafePenaltyMatrix _penaltyMatrix = penaltyMatrix ?? throw new ArgumentNullException(nameof(penaltyMatrix));

    public void CollectCandidates(
        ReadOnlySpan<char> word,
        ICollection<CorrectionCandidate<TTag>> destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (word.Length < MinWordLength ||
            word.Length > MaxWordLength ||
            _lexicon.AutomatonReader.IsForwardEmpty)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();

        int maxOmissions = word.Length >= 6 ? 3 : 2;
        var bestByWord = new Dictionary<string, CorrectionCandidate<TTag>>(StringComparer.Ordinal);
        Span<char> pathBuffer = stackalloc char[MaxDepthBuffer];

        // Pass 1: Pure omissions only (0..maxOmissions skipped FST characters, 0 substitutions)
        int nodesVisited = 0;
        SearchSubsequence(
            nodeOffset: 0,
            word,
            matchedCount: 0,
            omittedCount: 0,
            subUsed: 0,
            currentCost: 0f,
            depth: 0,
            prevCandidateChar: '\0',
            maxOmissions,
            maxSubs: 0,
            PureOmissionNodeBudget,
            ref nodesVisited,
            pathBuffer,
            bestByWord,
            cancellationToken);

        // Pass 2: Only skip when Pass 1 already found a single-char omission; 2-omission hits must never starve 1-omission+1-sub
        bool hasSingleOmissionHit = HasHitAtOrBelowCost(bestByWord, SingleOmissionSkipPass2Threshold);
        if (!hasSingleOmissionHit && word.Length >= 4)
        {
            int relaxedNodes = 0;
            SearchSubsequence(
                nodeOffset: 0,
                word,
                matchedCount: 0,
                omittedCount: 0,
                subUsed: 0,
                currentCost: 0f,
                depth: 0,
                prevCandidateChar: '\0',
                maxOmissions: Math.Min(2, maxOmissions),
                maxSubs: 1,
                RelaxedSubNodeBudget,
                ref relaxedNodes,
                pathBuffer,
                bestByWord,
                cancellationToken);
        }

        foreach (CorrectionCandidate<TTag> cand in bestByWord.Values)
            destination.Add(cand);
    }

    private void SearchSubsequence(
        int nodeOffset,
        ReadOnlySpan<char> typedWord,
        int matchedCount,
        int omittedCount,
        int subUsed,
        float currentCost,
        int depth,
        char prevCandidateChar,
        int maxOmissions,
        int maxSubs,
        int maxNodes,
        ref int nodesVisited,
        Span<char> pathBuffer,
        Dictionary<string, CorrectionCandidate<TTag>> bestByWord,
        CancellationToken cancellationToken)
    {
        if (nodesVisited >= maxNodes || currentCost > MaxAllowedOmissionCost)
            return;

        if ((nodesVisited & 0xFF) == 0)
            cancellationToken.ThrowIfCancellationRequested();

        nodesVisited++;

        FstAutomatonReader reader = _lexicon.AutomatonReader;
        if (!reader.TryReadForwardNodeForFuzzy(
                nodeOffset,
                out bool isFinalWithPayload,
                out int payloadOffset,
                out int arcsOffset,
                out byte arcCount))
        {
            return;
        }

        if (isFinalWithPayload && matchedCount == typedWord.Length && (omittedCount > 0 || subUsed > 0))
            TryRecordCandidate(reader, payloadOffset, pathBuffer[..depth], omittedCount, subUsed, currentCost, bestByWord);

        if (depth >= MaxDepthBuffer - 1 || arcCount == 0)
            return;

        // Branch A: Exact character match FIRST
        int exactArcIdx = -1;
        if (matchedCount < typedWord.Length)
        {
            char expectedChar = typedWord[matchedCount];
            for (int i = 0; i < arcCount; i++)
            {
                reader.ReadForwardArc(arcsOffset, i, out char transitionChar, out int nextOffset);
                if (transitionChar == expectedChar)
                {
                    exactArcIdx = i;
                    if (nextOffset >= 0)
                    {
                        pathBuffer[depth] = transitionChar;
                        SearchSubsequence(
                            nextOffset,
                            typedWord,
                            matchedCount + 1,
                            omittedCount,
                            subUsed,
                            currentCost,
                            depth + 1,
                            transitionChar,
                            maxOmissions,
                            maxSubs,
                            maxNodes,
                            ref nodesVisited,
                            pathBuffer,
                            bestByWord,
                            cancellationToken);
                    }

                    break;
                }
            }
        }

        // Branch B: Skip omitted character(s) along FST arcs
        if (omittedCount < maxOmissions && omittedCount + subUsed < maxOmissions)
        {
            for (int i = 0; i < arcCount; i++)
            {
                if (nodesVisited >= maxNodes)
                    return;

                if (i == exactArcIdx)
                    continue;

                reader.ReadForwardArc(arcsOffset, i, out char transitionChar, out int nextOffset);
                if (nextOffset < 0)
                    continue;

                // At depth 0, only allow a missing 1st character if its child node immediately accepts typedWord[0]
                if (matchedCount == 0 && !ChildHasArcForChar(reader, nextOffset, typedWord[0]))
                    continue;

                float stepCost = ComputeOmissionStepCost(
                    transitionChar,
                    prevCandidateChar,
                    depth,
                    typedWord.Length + omittedCount + 1,
                    omittedCount);

                float nextCost = currentCost + stepCost;
                if (nextCost > MaxAllowedOmissionCost)
                    continue;

                pathBuffer[depth] = transitionChar;
                SearchSubsequence(
                    nextOffset,
                    typedWord,
                    matchedCount,
                    omittedCount + 1,
                    subUsed,
                    nextCost,
                    depth + 1,
                    transitionChar,
                    maxOmissions,
                    maxSubs,
                    maxNodes,
                    ref nodesVisited,
                    pathBuffer,
                    bestByWord,
                    cancellationToken);
            }
        }

        // Branch C: Optional 1 tight phonetic/neighbor substitution (Pass 2 only)
        if (matchedCount < typedWord.Length &&
            subUsed < maxSubs &&
            omittedCount + subUsed < maxOmissions)
        {
            char typedChar = typedWord[matchedCount];
            for (int i = 0; i < arcCount; i++)
            {
                if (nodesVisited >= maxNodes)
                    return;

                if (i == exactArcIdx)
                    continue;

                reader.ReadForwardArc(arcsOffset, i, out char transitionChar, out int nextOffset);
                if (nextOffset < 0)
                    continue;

                float baseSub = _penaltyMatrix.GetSubstitutionCost(typedChar, transitionChar);
                if (baseSub > MaxRelaxedSubStepCost)
                    continue;

                float stepCost = baseSub * _penaltyMatrix.GetPositionalMultiplier(matchedCount, typedWord.Length);
                float nextCost = currentCost + stepCost;
                if (nextCost > MaxAllowedOmissionCost)
                    continue;

                pathBuffer[depth] = transitionChar;
                SearchSubsequence(
                    nextOffset,
                    typedWord,
                    matchedCount + 1,
                    omittedCount,
                    subUsed + 1,
                    nextCost,
                    depth + 1,
                    transitionChar,
                    maxOmissions,
                    maxSubs,
                    maxNodes,
                    ref nodesVisited,
                    pathBuffer,
                    bestByWord,
                    cancellationToken);
            }
        }
    }

    private float ComputeOmissionStepCost(
        char omittedChar,
        char prevCandidateChar,
        int depth,
        int targetLenEstimate,
        int priorOmissions)
    {
        if (depth > 0 && omittedChar == prevCandidateChar)
            return GeminationOmissionCost;

        float baseCost = _penaltyMatrix.GetInsertionCost(omittedChar);
        if (priorOmissions >= 1 && _ukVowels.Contains(omittedChar))
            baseCost *= 0.90f;

        return baseCost * _penaltyMatrix.GetPositionalMultiplier(depth, targetLenEstimate);
    }

    private static bool ChildHasArcForChar(FstAutomatonReader reader, int nodeOffset, char expected)
    {
        if (!reader.TryReadForwardNodeForFuzzy(nodeOffset, out _, out _, out int arcsOffset, out byte arcCount))
            return false;

        for (int i = 0; i < arcCount; i++)
        {
            reader.ReadForwardArc(arcsOffset, i, out char transitionChar, out _);
            if (transitionChar == expected)
                return true;
        }

        return false;
    }

    private void TryRecordCandidate(
        FstAutomatonReader reader,
        int payloadOffset,
        ReadOnlySpan<char> formSpan,
        int omittedCount,
        int subUsed,
        float editCost,
        Dictionary<string, CorrectionCandidate<TTag>> bestByWord)
    {
        if (!reader.TryReadForwardPayload(payloadOffset, out byte frequency, out int ruleIdsOffset, out ushort ruleCount) ||
            ruleCount == 0)
        {
            return;
        }

        // Preserve neutral 0f for single-edit ops; calibrate multi-edit confidence so abstention stays safe without distorting rank order
        float confidence = (omittedCount, subUsed) switch
        {
            (>= 3, 0) => 0.30f,
            (1, >= 1) => 0.35f,
            (>= 2, _) => 0.20f,
            _ => 0f
        };

        float baseScore = editCost - (frequency * 0.025f) - (confidence * 0.25f);
        string word = formSpan.ToString();

        if (bestByWord.TryGetValue(word, out CorrectionCandidate<TTag> existing) &&
            baseScore >= existing.BaseScore)
        {
            return;
        }

        var tagsets = new TTag[ruleCount];
        for (int i = 0; i < ruleCount; i++)
        {
            ushort ruleId = reader.ReadForwardRuleId(ruleIdsOffset, i);
            tagsets[i] = _lexicon.GetTagForForwardRule(ruleId);
        }

        bestByWord[word] = new CorrectionCandidate<TTag>(
            word,
            editCost,
            frequency,
            baseScore,
            tagsets,
            confidence,
            "OmissionFst");
    }

    private static bool HasHitAtOrBelowCost(Dictionary<string, CorrectionCandidate<TTag>> candidates, float maxCost)
    {
        foreach (CorrectionCandidate<TTag> candidate in candidates.Values)
        {
            if (candidate.EditDistance <= maxCost)
                return true;
        }

        return false;
    }
}
