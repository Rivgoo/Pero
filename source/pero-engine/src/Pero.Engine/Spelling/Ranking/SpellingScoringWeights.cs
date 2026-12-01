using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;

namespace Pero.Engine.Spelling.Ranking;

/// <summary>
/// Normalized 9-feature Log-Linear ranking weights governing channel cost, 2D keyboard trajectory,
/// lexical feature quality, linguistic context signals, and graceful abstention thresholds.
/// </summary>
public sealed record SpellingScoringWeights
{
    public float AlphaEdit { get; init; } = 1.00f;
    public float AlphaTrajectory { get; init; } = 0.25f;
    public float AlphaLexicalFeature { get; init; } = 0.35f;
    public float AlphaUnigram { get; init; } = 0.65f;
    public float AlphaBigram { get; init; } = 0.85f;
    public float AlphaTrigram { get; init; } = 1.25f;
    public float AlphaMorphology { get; init; } = 0.90f;
    public float AlphaSession { get; init; } = 0.80f;
    public float AlphaHeuristic { get; init; } = 0.55f;
    public float MaxUnigramBucket { get; init; } = 31.0f;
    public float MaxNgramByteScore { get; init; } = 255.0f;
    public float AbstentionMaxEditCost { get; init; } = 1.85f;

    public static SpellingScoringWeights Default { get; } = new();

    public Result Validate()
    {
        if (!IsNonNegativeFinite(AlphaEdit) ||
            !IsNonNegativeFinite(AlphaTrajectory) ||
            !IsNonNegativeFinite(AlphaLexicalFeature) ||
            !IsNonNegativeFinite(AlphaUnigram) ||
            !IsNonNegativeFinite(AlphaBigram) ||
            !IsNonNegativeFinite(AlphaTrigram) ||
            !IsNonNegativeFinite(AlphaMorphology) ||
            !IsNonNegativeFinite(AlphaSession) ||
            !IsNonNegativeFinite(AlphaHeuristic) ||
            !IsStrictlyPositiveFinite(MaxUnigramBucket) ||
            !IsStrictlyPositiveFinite(MaxNgramByteScore) ||
            !IsStrictlyPositiveFinite(AbstentionMaxEditCost))
        {
            return Error.Validation(
                "ScoringWeights.Invalid",
                "Spelling scoring weights must be finite and non-negative, with positive normalization denominators and abstention threshold.");
        }

        return Result.Ok();
    }

    private static bool IsNonNegativeFinite(float value) => float.IsFinite(value) && value >= 0f;
    private static bool IsStrictlyPositiveFinite(float value) => float.IsFinite(value) && value > 0f;
}
