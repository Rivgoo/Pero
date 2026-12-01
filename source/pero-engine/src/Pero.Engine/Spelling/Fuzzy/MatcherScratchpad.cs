using Pero.Engine.Spelling.Penalty;

namespace Pero.Engine.Spelling.Fuzzy;

/// <summary>
/// Thread-confined stack-allocated scratchpad passed into <see cref="DamerauLevenshteinState"/>
/// so concurrent fuzzy searches share zero mutable state.
/// </summary>
internal readonly ref struct MatcherScratchpad
{
    public MatcherScratchpad(
        ReadOnlySpan<float> positionMultipliers,
        ReadOnlySpan<float> deletionCosts,
        SafePenaltyMatrix penaltyMatrix,
        float transpositionCost,
        float crossHandTranspositionCost,
        float repeatedCharCost,
        float fatFingerCost)
    {
        PositionMultipliers = positionMultipliers;
        DeletionCosts = deletionCosts;
        PenaltyMatrix = penaltyMatrix;
        TranspositionCost = transpositionCost;
        CrossHandTranspositionCost = crossHandTranspositionCost;
        RepeatedCharCost = repeatedCharCost;
        FatFingerCost = fatFingerCost;
    }

    public ReadOnlySpan<float> PositionMultipliers { get; }
    public ReadOnlySpan<float> DeletionCosts { get; }
    public SafePenaltyMatrix PenaltyMatrix { get; }
    public float TranspositionCost { get; }
    public float CrossHandTranspositionCost { get; }
    public float RepeatedCharCost { get; }
    public float FatFingerCost { get; }
}
