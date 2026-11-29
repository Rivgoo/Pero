using System.Runtime.CompilerServices;

namespace Pero.Engine.Spelling.Fuzzy;

internal readonly ref struct DamerauLevenshteinState
{
    private readonly ReadOnlySpan<float> _prevDistances;
    private readonly ReadOnlySpan<float> _prevPrevDistances;
    private readonly char _prevChar;

    public DamerauLevenshteinState(
        ReadOnlySpan<float> prevDistances,
        ReadOnlySpan<float> prevPrevDistances,
        char prevChar)
    {
        _prevDistances = prevDistances;
        _prevPrevDistances = prevPrevDistances;
        _prevChar = prevChar;
    }

    public static DamerauLevenshteinState CreateInitial(
        ReadOnlySpan<char> targetWord,
        Span<float> buffer,
        in MatcherScratchpad scratchpad)
    {
        buffer[0] = 0f;
        for (int i = 1; i <= targetWord.Length; i++)
        {
            float insertCost = i > 1 && targetWord[i - 1] == targetWord[i - 2]
                ? scratchpad.RepeatedCharCost
                : scratchpad.InsertionCosts[i - 1];

            buffer[i] = buffer[i - 1] + (insertCost * scratchpad.PositionMultipliers[i - 1]);
        }

        return new DamerauLevenshteinState(buffer, [], '\0');
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public DamerauLevenshteinState Step(
        char candidateChar,
        ReadOnlySpan<char> userWord,
        Span<float> currentBuffer,
        in MatcherScratchpad scratchpad)
    {
        currentBuffer[0] = _prevDistances[0] + scratchpad.PenaltyMatrix.GetDeletionCost(candidateChar);
        int userLen = userWord.Length;

        for (int i = 1; i <= userLen; i++)
        {
            char userChar = userWord[i - 1];
            float multiplier = scratchpad.PositionMultipliers[i - 1];

            float insertCost = i > 1 && userChar == userWord[i - 2]
                ? currentBuffer[i - 1] + (scratchpad.RepeatedCharCost * multiplier)
                : currentBuffer[i - 1] + (scratchpad.InsertionCosts[i - 1] * multiplier);

            float deleteCost = candidateChar == _prevChar
                ? _prevDistances[i] + (scratchpad.RepeatedCharCost * multiplier)
                : _prevDistances[i] + (scratchpad.PenaltyMatrix.GetDeletionCost(candidateChar) * multiplier);

            float subCost = _prevDistances[i - 1] +
                (scratchpad.PenaltyMatrix.GetSubstitutionCost(userChar, candidateChar) * multiplier);

            float minCost = insertCost < deleteCost ? insertCost : deleteCost;
            if (subCost < minCost)
                minCost = subCost;

            if (i > 1 && !_prevPrevDistances.IsEmpty &&
                userWord[i - 1] == _prevChar && userWord[i - 2] == candidateChar)
            {
                float transpositionCost = _prevPrevDistances[i - 2] + (scratchpad.TranspositionCost * multiplier);
                if (transpositionCost < minCost)
                    minCost = transpositionCost;
            }

            currentBuffer[i] = minCost;
        }

        return new DamerauLevenshteinState(currentBuffer, _prevDistances, candidateChar);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool CanMatch(float maxDistance)
    {
        for (int i = 0; i < _prevDistances.Length; i++)
        {
            if (_prevDistances[i] <= maxDistance)
                return true;
        }

        return false;
    }

    public float GetFinalDistance() => _prevDistances[^1];
}
