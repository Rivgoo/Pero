using Pero.Engine.Spelling.Penalty;

namespace Pero.Engine.Spelling.Kinematics;

/// <summary>
/// Allocation-free 2D keyboard polyline trajectory similarity scorer breaking equal-edit-distance ties
/// in favor of equal-length candidates whose physical finger path closely hugs the typed trajectory.
/// </summary>
public static class TrajectorySimilarityScorer
{
    private const int MaxStackLength = 64;

    public static float ComputeNormalizedMsd(
        ReadOnlySpan<char> typedWord,
        ReadOnlySpan<char> candidateWord,
        SafePenaltyMatrix penaltyMatrix)
    {
        ArgumentNullException.ThrowIfNull(penaltyMatrix);

        if (typedWord.IsEmpty ||
            typedWord.Length != candidateWord.Length ||
            penaltyMatrix.Kinematics.AlphabetSize == 0)
        {
            return 0f;
        }

        int len = typedWord.Length;
        if (len <= MaxStackLength)
        {
            Span<int> typedIndices = stackalloc int[len];
            Span<int> candIndices = stackalloc int[len];
            FillIndices(typedWord, typedIndices, penaltyMatrix);
            FillIndices(candidateWord, candIndices, penaltyMatrix);
            return penaltyMatrix.Kinematics.ComputeNormalizedTrajectoryMsd(typedIndices, candIndices);
        }

        int[] heapTyped = new int[len];
        int[] heapCand = new int[len];
        FillIndices(typedWord, heapTyped, penaltyMatrix);
        FillIndices(candidateWord, heapCand, penaltyMatrix);
        return penaltyMatrix.Kinematics.ComputeNormalizedTrajectoryMsd(heapTyped, heapCand);
    }

    private static void FillIndices(ReadOnlySpan<char> word, Span<int> indices, SafePenaltyMatrix penaltyMatrix)
    {
        for (int i = 0; i < word.Length; i++)
            indices[i] = penaltyMatrix.GetCharIndex(word[i]);
    }
}
