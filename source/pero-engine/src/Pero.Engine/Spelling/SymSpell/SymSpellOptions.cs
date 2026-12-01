using Pero.Core.Common.Guards;

namespace Pero.Engine.Spelling.SymSpell;

public sealed class SymSpellOptions
{
    public SymSpellOptions(
        int maxWordLength = 24,
        int minSplitWordLength = 4,
        int minSplitPartLength = 1,
        float maxSubstitutionStepCost = 1.10f,
        float frequencyWeight = 0.021f,
        float repeatedCharDeletionCost = 0.15f,
        float transpositionCost = 0.40f,
        float singleCharSplitCost = 0.75f,
        float multiCharSplitCost = 0.40f,
        float crossHandTranspositionCost = 0.28f,
        float fatFingerDeletionCost = 0.25f,
        float collinearGlideDeletionCost = 0.22f,
        float edgeNoiseDeletionCost = 0.24f,
        IReadOnlySet<char>? leftEdgeNoiseChars = null,
        IReadOnlySet<char>? rightEdgeNoiseChars = null)
    {
        Guard.InRange(maxWordLength, 1, 64);
        Guard.Positive(minSplitWordLength);
        Guard.Positive(minSplitPartLength);
        Guard.Positive(maxSubstitutionStepCost);
        Guard.NonNegative(frequencyWeight);
        Guard.NonNegative(repeatedCharDeletionCost);
        Guard.NonNegative(transpositionCost);
        Guard.NonNegative(singleCharSplitCost);
        Guard.NonNegative(multiCharSplitCost);
        Guard.NonNegative(crossHandTranspositionCost);
        Guard.NonNegative(fatFingerDeletionCost);
        Guard.NonNegative(collinearGlideDeletionCost);
        Guard.NonNegative(edgeNoiseDeletionCost);

        MaxWordLength = maxWordLength;
        MinSplitWordLength = minSplitWordLength;
        MinSplitPartLength = minSplitPartLength;
        MaxSubstitutionStepCost = maxSubstitutionStepCost;
        FrequencyWeight = frequencyWeight;
        RepeatedCharDeletionCost = repeatedCharDeletionCost;
        TranspositionCost = transpositionCost;
        SingleCharSplitCost = singleCharSplitCost;
        MultiCharSplitCost = multiCharSplitCost;
        CrossHandTranspositionCost = crossHandTranspositionCost;
        FatFingerDeletionCost = fatFingerDeletionCost;
        CollinearGlideDeletionCost = collinearGlideDeletionCost;
        EdgeNoiseDeletionCost = edgeNoiseDeletionCost;
        LeftEdgeNoiseChars = leftEdgeNoiseChars;
        RightEdgeNoiseChars = rightEdgeNoiseChars;
    }

    public int MaxWordLength { get; }
    public int MinSplitWordLength { get; }
    public int MinSplitPartLength { get; }
    public float MaxSubstitutionStepCost { get; }
    public float FrequencyWeight { get; }
    public float RepeatedCharDeletionCost { get; }
    public float TranspositionCost { get; }
    public float SingleCharSplitCost { get; }
    public float MultiCharSplitCost { get; }
    public float CrossHandTranspositionCost { get; }
    public float FatFingerDeletionCost { get; }
    public float CollinearGlideDeletionCost { get; }
    public float EdgeNoiseDeletionCost { get; }
    public IReadOnlySet<char>? LeftEdgeNoiseChars { get; }
    public IReadOnlySet<char>? RightEdgeNoiseChars { get; }
}
