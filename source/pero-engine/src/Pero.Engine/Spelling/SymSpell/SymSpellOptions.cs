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
        float multiCharSplitCost = 0.40f)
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

        MaxWordLength = maxWordLength;
        MinSplitWordLength = minSplitWordLength;
        MinSplitPartLength = minSplitPartLength;
        MaxSubstitutionStepCost = maxSubstitutionStepCost;
        FrequencyWeight = frequencyWeight;
        RepeatedCharDeletionCost = repeatedCharDeletionCost;
        TranspositionCost = transpositionCost;
        SingleCharSplitCost = singleCharSplitCost;
        MultiCharSplitCost = multiCharSplitCost;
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
}
