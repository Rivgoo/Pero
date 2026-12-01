using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;

namespace Pero.Engine.Spelling.Resolvers;

public readonly record struct RleResolutionResult<TTag>
    where TTag : MorphologicalTag
{
    public RleResolutionResult(
        IReadOnlyList<CorrectionCandidate<TTag>> directMatches,
        string? chainedSkeleton,
        string? preserveDoubleSkeleton = null)
    {
        DirectMatches = directMatches;
        ChainedSkeleton = chainedSkeleton;
        PreserveDoubleSkeleton = preserveDoubleSkeleton;
    }

    public IReadOnlyList<CorrectionCandidate<TTag>> DirectMatches { get; }
    public string? ChainedSkeleton { get; }
    public string? PreserveDoubleSkeleton { get; }
}

/// <summary>
/// Tier-1A deterministic Run-Length Encoding (RLE) collapser recovering expressive/stuck-key elongations
/// (TYP-A12, TYP-A13) and emitting both 1-collapsed and run-2-preserving skeletons for chained recovery (TYP-H02..H04).
/// </summary>
public sealed class RunLengthElongationResolver<TTag>(IMorphologicalLexicon<TTag> lexicon)
    where TTag : MorphologicalTag
{
    private const int MaxWordLength = 64;
    private const int MaxCombinatorialRuns = 5;
    private const float BaseRleCost = 0.12f;
    private const float RleConfidence = 0.94f;
    private const float CollapsedUnstretchedDoublePenalty = 0.28f;
    private const float CollapsedUnstretchedDoubleConfidence = 0.55f;

    private readonly IMorphologicalLexicon<TTag> _lexicon = lexicon ?? throw new ArgumentNullException(nameof(lexicon));

    public RleResolutionResult<TTag> Resolve(ReadOnlySpan<char> word)
    {
        if (word.Length < 3 || word.Length > MaxWordLength)
            return new RleResolutionResult<TTag>([], null);

        Span<CharRun> runs = stackalloc CharRun[word.Length];
        Span<int> multiRunPositions = stackalloc int[word.Length];
        int runCount = 0;
        int multiCount = 0;
        int maxRun = 0;
        bool hasLengthTwoRun = false;

        int i = 0;
        while (i < word.Length)
        {
            char ch = word[i];
            int start = i;
            while (i < word.Length && word[i] == ch)
                i++;

            int runLen = i - start;
            if (runLen > maxRun)
                maxRun = runLen;

            if (runLen == 2)
                hasLengthTwoRun = true;

            if (runLen >= 2)
                multiRunPositions[multiCount++] = runCount;

            runs[runCount++] = new CharRun(ch, runLen);
        }

        if (maxRun < 3)
            return new RleResolutionResult<TTag>([], null);

        Span<char> buffer = stackalloc char[word.Length];
        var matches = new List<CorrectionCandidate<TTag>>(4);

        if (multiCount <= MaxCombinatorialRuns)
        {
            int maskCount = 1 << multiCount;
            for (int mask = 0; mask < maskCount; mask++)
                TryEmitReduction(word.Length, runs[..runCount], multiRunPositions[..multiCount], mask, buffer, matches);
        }
        else
        {
            TryEmitReduction(word.Length, runs[..runCount], multiRunPositions[..multiCount], 0, buffer, matches);
            TryEmitReduction(word.Length, runs[..runCount], multiRunPositions[..multiCount], -1, buffer, matches);
        }

        string? preserveDoubleSkeleton = null;
        if (hasLengthTwoRun)
        {
            int keepDoubleLen = MaterializeCollapse3PlusOnly(runs[..runCount], buffer);
            preserveDoubleSkeleton = buffer[..keepDoubleLen].ToString();
        }

        if (matches.Count > 0)
        {
            matches.Sort();
            return new RleResolutionResult<TTag>(matches, null, preserveDoubleSkeleton);
        }

        int skeletonLen = MaterializeMask(runs[..runCount], multiRunPositions[..multiCount], 0, buffer, out _);
        return new RleResolutionResult<TTag>([], buffer[..skeletonLen].ToString(), preserveDoubleSkeleton);
    }

    private void TryEmitReduction(
        int originalLength,
        ReadOnlySpan<CharRun> runs,
        ReadOnlySpan<int> multiRunPositions,
        int mask,
        Span<char> buffer,
        List<CorrectionCandidate<TTag>> matches)
    {
        int written = MaterializeMask(runs, multiRunPositions, mask, buffer, out bool collapsedUnstretchedDouble);
        ReadOnlySpan<char> candidateSpan = buffer[..written];

        if (!_lexicon.TryGetFrequencyAndTags(candidateSpan, out byte freq, out TTag[] tags))
            return;

        int dropped = originalLength - written;
        float editCost = BaseRleCost + (0.02f * Math.Min(10, dropped));
        float confidence = RleConfidence;

        if (collapsedUnstretchedDouble)
        {
            editCost += CollapsedUnstretchedDoublePenalty;
            confidence = CollapsedUnstretchedDoubleConfidence;
        }

        float baseScore = editCost - (freq * 0.025f) - (confidence * 0.40f);

        matches.Add(new CorrectionCandidate<TTag>(
            candidateSpan.ToString(),
            editCost,
            freq,
            baseScore,
            tags,
            confidence,
            "RleElongation"));
    }

    private static int MaterializeMask(
        ReadOnlySpan<CharRun> runs,
        ReadOnlySpan<int> multiRunPositions,
        int mask,
        Span<char> destination,
        out bool collapsedUnstretchedDouble)
    {
        int written = 0;
        int multiIdx = 0;
        collapsedUnstretchedDouble = false;

        for (int r = 0; r < runs.Length; r++)
        {
            int emitCount = 1;
            if (multiIdx < multiRunPositions.Length && multiRunPositions[multiIdx] == r)
            {
                bool keepDouble = mask < 0 || (((mask >> multiIdx) & 1) != 0);
                if (keepDouble)
                    emitCount = 2;
                else if (runs[r].Length == 2)
                    collapsedUnstretchedDouble = true;

                multiIdx++;
            }

            for (int k = 0; k < emitCount; k++)
                destination[written++] = runs[r].Character;
        }

        return written;
    }

    private static int MaterializeCollapse3PlusOnly(ReadOnlySpan<CharRun> runs, Span<char> destination)
    {
        int written = 0;
        for (int r = 0; r < runs.Length; r++)
        {
            int emitCount = runs[r].Length == 2 ? 2 : 1;
            for (int k = 0; k < emitCount; k++)
                destination[written++] = runs[r].Character;
        }

        return written;
    }

    private readonly record struct CharRun(char Character, int Length);
}
