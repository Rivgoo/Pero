using Pero.Core.Common.Guards;

namespace Pero.Engine.Spelling.Fuzzy;

public sealed class FuzzySearchOptions
{
    public const int HardMaxWordLength = 32;
    public const int HardMaxDepthBuffer = 36;

    public FuzzySearchOptions(
        int maxResults = 5,
        float maxInitialDistance = 2.0f,
        int maxWordLength = 32,
        int maxNodesVisited = 50_000,
        float frequencyWeight = 0.05f,
        float transpositionCost = 0.40f,
        float repeatedCharCost = 0.10f,
        int cacheEntriesPerGeneration = 2_048,
        float crossHandTranspositionCost = 0.28f,
        float fatFingerCost = 0.28f)
    {
        Guard.InRange(maxResults, 1, 32);
        Guard.Positive(maxInitialDistance);
        Guard.InRange(maxWordLength, 1, HardMaxWordLength);
        Guard.Positive(maxNodesVisited);
        Guard.NonNegative(frequencyWeight);
        Guard.NonNegative(transpositionCost);
        Guard.NonNegative(repeatedCharCost);
        Guard.Positive(cacheEntriesPerGeneration);
        Guard.NonNegative(crossHandTranspositionCost);
        Guard.NonNegative(fatFingerCost);

        MaxResults = maxResults;
        MaxInitialDistance = maxInitialDistance;
        MaxWordLength = maxWordLength;
        MaxNodesVisited = maxNodesVisited;
        FrequencyWeight = frequencyWeight;
        TranspositionCost = transpositionCost;
        RepeatedCharCost = repeatedCharCost;
        CacheEntriesPerGeneration = cacheEntriesPerGeneration;
        CrossHandTranspositionCost = crossHandTranspositionCost;
        FatFingerCost = fatFingerCost;
    }

    public int MaxResults { get; }
    public float MaxInitialDistance { get; }
    public int MaxWordLength { get; }
    public int MaxNodesVisited { get; }
    public float FrequencyWeight { get; }
    public float TranspositionCost { get; }
    public float RepeatedCharCost { get; }
    public int CacheEntriesPerGeneration { get; }
    public float CrossHandTranspositionCost { get; }
    public float FatFingerCost { get; }
}
