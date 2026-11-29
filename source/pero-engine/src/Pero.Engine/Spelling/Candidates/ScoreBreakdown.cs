using Pero.Core.Engine;

namespace Pero.Engine.Spelling.Candidates;

/// <summary>
/// Normalized Log-Linear feature breakdown explaining why a candidate received its final rank.
/// </summary>
public readonly record struct ScoreBreakdown(
    float TotalEnergy,
    float EditCost,
    float UnigramPrior,
    float BigramContext,
    float TrigramContext,
    float MorphologicalAgreement,
    float SessionBonus,
    float HeuristicConfidence)
{
    public ScoredCandidateTrace ToTrace(string word) =>
        new(
            word,
            TotalEnergy,
            EditCost,
            UnigramPrior,
            BigramContext,
            TrigramContext,
            MorphologicalAgreement,
            SessionBonus,
            HeuristicConfidence);
}
