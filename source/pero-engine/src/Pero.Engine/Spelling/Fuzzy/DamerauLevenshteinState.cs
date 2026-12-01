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
            float deleteExtraUserCharCost = i > 1 && targetWord[i - 1] == targetWord[i - 2]
                ? scratchpad.RepeatedCharCost
                : scratchpad.DeletionCosts[i - 1];

            buffer[i] = buffer[i - 1] + (deleteExtraUserCharCost * scratchpad.PositionMultipliers[i - 1]);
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
        float baseCandidateInsertCost = candidateChar == _prevChar
            ? scratchpad.RepeatedCharCost
            : scratchpad.PenaltyMatrix.GetInsertionCost(candidateChar);

        currentBuffer[0] = _prevDistances[0] + baseCandidateInsertCost;
        int userLen = userWord.Length;

        for (int i = 1; i <= userLen; i++)
        {
            char userChar = userWord[i - 1];
            float multiplier = scratchpad.PositionMultipliers[i - 1];

            // Move RIGHT: delete extraneous character typed by user
            float baseDeleteUser = ResolveUserDeletionCost(userWord, i, candidateChar, in scratchpad);
            float deleteUserCost = currentBuffer[i - 1] + (baseDeleteUser * multiplier);

            // Move DOWN: insert missing candidate character omitted by user
            float insertMissingCost = _prevDistances[i] + (baseCandidateInsertCost * multiplier);

            // Move DIAGONAL: match or substitute
            float subCost = _prevDistances[i - 1] +
                (scratchpad.PenaltyMatrix.GetSubstitutionCost(userChar, candidateChar) * multiplier);

            float minCost = deleteUserCost < insertMissingCost ? deleteUserCost : insertMissingCost;
            if (subCost < minCost)
                minCost = subCost;

            if (i > 1 && !_prevPrevDistances.IsEmpty &&
                userWord[i - 1] == _prevChar && userWord[i - 2] == candidateChar)
            {
                float baseTransp = scratchpad.PenaltyMatrix.IsCrossHand(candidateChar, _prevChar)
                    ? scratchpad.CrossHandTranspositionCost
                    : scratchpad.TranspositionCost;

                float transpositionCost = _prevPrevDistances[i - 2] + (baseTransp * multiplier);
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ResolveUserDeletionCost(
        ReadOnlySpan<char> userWord,
        int oneBasedIndex,
        char matchedCandidateChar,
        in MatcherScratchpad scratchpad)
    {
        int idx = oneBasedIndex - 1;
        char userChar = userWord[idx];

        if (idx > 0 && userChar == userWord[idx - 1])
            return scratchpad.RepeatedCharCost;

        float defaultCost = scratchpad.DeletionCosts[idx];

        // Discount fat-finger chord insertion strictly when immediately following an actually matched key
        if (idx > 0 &&
            userWord[idx - 1] == matchedCandidateChar &&
            scratchpad.PenaltyMatrix.IsPhysicalNeighbor(userChar, matchedCandidateChar) &&
            scratchpad.FatFingerCost < defaultCost)
        {
            return scratchpad.FatFingerCost;
        }

        return defaultCost;
    }
}
