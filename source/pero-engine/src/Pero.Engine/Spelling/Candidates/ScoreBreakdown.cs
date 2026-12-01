using Pero.Core.Engine;

namespace Pero.Engine.Spelling.Candidates;

/// <summary>
/// Normalized 9-feature Log-Linear breakdown explaining why a candidate received its final rank.
/// </summary>
public readonly record struct ScoreBreakdown(
    float TotalEnergy,
    float EditCost,
    float UnigramPrior,
    float BigramContext,
    float TrigramContext,
    float MorphologicalAgreement,
    float SessionBonus,
    float HeuristicConfidence,
    float TrajectoryPenalty = 0f,
    float LexicalFeaturePenalty = 0f)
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
            HeuristicConfidence,
            TrajectoryPenalty,
            LexicalFeaturePenalty);
}
