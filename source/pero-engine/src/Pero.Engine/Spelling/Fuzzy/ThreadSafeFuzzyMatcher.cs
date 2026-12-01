using Pero.Core.Morphology;
using Pero.Engine.Data.Caching;
using Pero.Engine.Data.Fst;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Penalty;

namespace Pero.Engine.Spelling.Fuzzy;

/// <summary>
/// Thread-safe, branch-and-bound kinematics-weighted Damerau-Levenshtein searcher traversing <see cref="FstAutomatonReader"/>
/// using stack-allocated per-request DP buffers, strict edit-distance pruning, Top-K retention,
/// zero-allocation rejection on full pools, bounded caching, and a strict node-visit budget.
/// </summary>
public sealed class ThreadSafeFuzzyMatcher<TTag> where TTag : MorphologicalTag
{
    private const byte MaxFrequencyBucket = 31;

    private readonly FstMorphologicalLexicon<TTag> _lexicon;
    private readonly SafePenaltyMatrix _penaltyMatrix;
    private readonly FuzzySearchOptions _options;
    private readonly BoundedLookupCache<string, CorrectionCandidate<TTag>[]> _cache;
    private readonly float _maxFrequencyBonus;

    public ThreadSafeFuzzyMatcher(
        FstMorphologicalLexicon<TTag> lexicon,
        SafePenaltyMatrix penaltyMatrix,
        FuzzySearchOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(penaltyMatrix);

        _lexicon = lexicon;
        _penaltyMatrix = penaltyMatrix;
        _options = options ?? new FuzzySearchOptions();
        _cache = new BoundedLookupCache<string, CorrectionCandidate<TTag>[]>(_options.CacheEntriesPerGeneration, StringComparer.Ordinal);
        _maxFrequencyBonus = MaxFrequencyBucket * _options.FrequencyWeight;
    }

    public IReadOnlyList<CorrectionCandidate<TTag>> Suggest(string targetWord, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(targetWord) ||
            targetWord.Length > _options.MaxWordLength ||
            _lexicon.AutomatonReader.IsForwardEmpty)
        {
            return [];
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (_cache.TryGetValue(targetWord, out CorrectionCandidate<TTag>[]? cached))
            return cached;

        CorrectionCandidate<TTag>[] computed = SearchAutomaton(targetWord, _options.MaxNodesVisited, cancellationToken);
        _cache.Set(targetWord, computed);
        return computed;
    }

    public CacheStatistics CreateCacheStatistics() => _cache.CreateStatistics();

    public void ClearCache() => _cache.Clear();

    private CorrectionCandidate<TTag>[] SearchAutomaton(
        string targetWord,
        int maxNodesVisited,
        CancellationToken cancellationToken)
    {
        int len = targetWord.Length;
        Span<float> posMultipliers = stackalloc float[len];
        Span<float> deletionCosts = stackalloc float[len];

        for (int i = 0; i < len; i++)
        {
            posMultipliers[i] = _penaltyMatrix.GetPositionalMultiplier(i, len);
            deletionCosts[i] = _penaltyMatrix.GetDeletionCost(targetWord[i]);
        }

        var scratchpad = new MatcherScratchpad(
            posMultipliers,
            deletionCosts,
            _penaltyMatrix,
            _options.TranspositionCost,
            _options.CrossHandTranspositionCost,
            _options.RepeatedCharCost,
            _options.FatFingerCost);

        int maxRows = Math.Min(len + 4, FuzzySearchOptions.HardMaxDepthBuffer);
        int rowLength = len + 1;
        Span<float> matrixBuffer = stackalloc float[maxRows * rowLength];
        Span<float> initialRow = matrixBuffer[..rowLength];

        ReadOnlySpan<char> targetSpan = targetWord.AsSpan();
        DamerauLevenshteinState initialState = DamerauLevenshteinState.CreateInitial(targetSpan, initialRow, in scratchpad);

        Span<char> currentWord = stackalloc char[maxRows];
        var pool = new CandidatePool(_options.MaxResults, _options.MaxInitialDistance);
        int nodesVisited = 0;

        TraverseFst(
            nodeOffset: 0,
            targetSpan,
            initialState,
            matrixBuffer,
            rowLength,
            maxRows,
            currentWord,
            depth: 0,
            in scratchpad,
            pool,
            maxNodesVisited,
            ref nodesVisited,
            cancellationToken);

        return pool.ToArray();
    }

    private void TraverseFst(
        int nodeOffset,
        ReadOnlySpan<char> targetWord,
        DamerauLevenshteinState currentState,
        Span<float> matrixBuffer,
        int rowLength,
        int maxRows,
        Span<char> currentWord,
        int depth,
        in MatcherScratchpad scratchpad,
        CandidatePool pool,
        int maxNodesVisited,
        ref int nodesVisited,
        CancellationToken cancellationToken)
    {
        if (nodesVisited >= maxNodesVisited)
            return;

        if ((nodesVisited & 0xFF) == 0)
            cancellationToken.ThrowIfCancellationRequested();

        nodesVisited++;

        float dynamicBound = ComputeActiveDistanceBound(pool);
        if (!currentState.CanMatch(dynamicBound))
            return;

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

        if (isFinalWithPayload)
        {
            float finalDistance = currentState.GetFinalDistance();
            if (finalDistance <= dynamicBound)
                TryCaptureCandidate(reader, payloadOffset, currentWord[..depth], targetWord.Length, finalDistance, pool);
        }

        int nextDepth = depth + 1;
        if (nextDepth >= maxRows)
            return;

        Span<float> nextRow = matrixBuffer.Slice(nextDepth * rowLength, rowLength);

        for (int i = 0; i < arcCount; i++)
        {
            if (nodesVisited >= maxNodesVisited)
                return;

            reader.ReadForwardArc(arcsOffset, i, out char transitionChar, out int nextOffset);
            if (nextOffset < 0)
                continue;

            DamerauLevenshteinState nextState = currentState.Step(transitionChar, targetWord, nextRow, in scratchpad);
            currentWord[depth] = transitionChar;

            TraverseFst(
                nextOffset,
                targetWord,
                nextState,
                matrixBuffer,
                rowLength,
                maxRows,
                currentWord,
                nextDepth,
                in scratchpad,
                pool,
                maxNodesVisited,
                ref nodesVisited,
                cancellationToken);

            if (pool.IsFull && !currentState.CanMatch(ComputeActiveDistanceBound(pool)))
                return;
        }
    }

    private float ComputeActiveDistanceBound(CandidatePool pool) =>
        pool.IsFull
            ? Math.Min(_options.MaxInitialDistance, pool.WorstScore + _maxFrequencyBonus)
            : _options.MaxInitialDistance;

    private void TryCaptureCandidate(
        FstAutomatonReader reader,
        int payloadOffset,
        ReadOnlySpan<char> form,
        int targetWordLength,
        float distance,
        CandidatePool pool)
    {
        if (targetWordLength >= 6 && form.Length <= targetWordLength - 4 && distance > 1.35f)
            return;

        if (!reader.TryReadForwardPayload(payloadOffset, out byte frequency, out int ruleIdsOffset, out ushort ruleCount) ||
            ruleCount == 0)
        {
            return;
        }

        float baseScore = distance - (frequency * _options.FrequencyWeight);
        if (pool.IsFull && baseScore >= pool.WorstScore)
            return;

        var tagsets = new TTag[ruleCount];
        for (int i = 0; i < ruleCount; i++)
        {
            ushort ruleId = reader.ReadForwardRuleId(ruleIdsOffset, i);
            tagsets[i] = _lexicon.GetTagForForwardRule(ruleId);
        }

        var candidate = new CorrectionCandidate<TTag>(
            form.ToString(),
            distance,
            frequency,
            baseScore,
            tagsets,
            heuristicConfidence: 0f,
            source: "Fuzzy");

        pool.TryAdd(candidate);
    }

    private sealed class CandidatePool
    {
        private readonly CorrectionCandidate<TTag>[] _items;
        private readonly int _capacity;
        private int _count;

        public CandidatePool(int capacity, float initialMaxDistance)
        {
            _capacity = capacity;
            _items = new CorrectionCandidate<TTag>[capacity];
            WorstScore = initialMaxDistance;
        }

        public float WorstScore { get; private set; }
        public bool IsFull => _count >= _capacity;

        public void TryAdd(CorrectionCandidate<TTag> candidate)
        {
            if (IsFull && candidate.BaseScore >= WorstScore)
                return;

            for (int i = 0; i < _count; i++)
            {
                if (!string.Equals(_items[i].Word, candidate.Word, StringComparison.Ordinal))
                    continue;

                if (candidate.BaseScore < _items[i].BaseScore)
                {
                    _items[i] = candidate;
                    RecomputeOrder();
                }

                return;
            }

            if (_count < _capacity)
                _items[_count++] = candidate;
            else
                _items[_count - 1] = candidate;

            RecomputeOrder();
        }

        public CorrectionCandidate<TTag>[] ToArray()
        {
            if (_count == 0)
                return [];

            var result = new CorrectionCandidate<TTag>[_count];
            Array.Copy(_items, result, _count);
            return result;
        }

        private void RecomputeOrder()
        {
            Array.Sort(_items, 0, _count);
            if (_count == _capacity)
                WorstScore = _items[_count - 1].BaseScore;
        }
    }
}
