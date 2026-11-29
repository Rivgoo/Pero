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
        ReadOnlySpan<float> insertionCosts,
        SafePenaltyMatrix penaltyMatrix,
        float transpositionCost,
        float repeatedCharCost)
    {
        PositionMultipliers = positionMultipliers;
        InsertionCosts = insertionCosts;
        PenaltyMatrix = penaltyMatrix;
        TranspositionCost = transpositionCost;
        RepeatedCharCost = repeatedCharCost;
    }

    public ReadOnlySpan<float> PositionMultipliers { get; }
    public ReadOnlySpan<float> InsertionCosts { get; }
    public SafePenaltyMatrix PenaltyMatrix { get; }
    public float TranspositionCost { get; }
    public float RepeatedCharCost { get; }
}
