using Pero.Core.Common.Guards;

namespace Pero.Engine.Spelling.RealWord;

public sealed class RealWordDetectionOptions
{
    public RealWordDetectionOptions(
        float energyMarginThreshold = 1.85f,
        float rareWordEnergyMarginThreshold = 1.45f,
        float maxBiomechanicalDistance = 0.45f,
        byte minTrigramScore = 60,
        byte minLeftBigramScore = 80,
        byte minRightBigramScore = 60,
        int minSentenceWordCount = 3)
    {
        Guard.Positive(energyMarginThreshold);
        Guard.Positive(rareWordEnergyMarginThreshold);
        Guard.Positive(maxBiomechanicalDistance);
        Guard.Positive(minSentenceWordCount);

        EnergyMarginThreshold = energyMarginThreshold;
        RareWordEnergyMarginThreshold = rareWordEnergyMarginThreshold;
        MaxBiomechanicalDistance = maxBiomechanicalDistance;
        MinTrigramScore = minTrigramScore;
        MinLeftBigramScore = minLeftBigramScore;
        MinRightBigramScore = minRightBigramScore;
        MinSentenceWordCount = minSentenceWordCount;
    }

    public float EnergyMarginThreshold { get; }
    public float RareWordEnergyMarginThreshold { get; }
    public float MaxBiomechanicalDistance { get; }
    public byte MinTrigramScore { get; }
    public byte MinLeftBigramScore { get; }
    public byte MinRightBigramScore { get; }
    public int MinSentenceWordCount { get; }
}
