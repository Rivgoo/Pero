using Pero.Core.Diagnostics;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Morphology;
using Pero.Core.Text;

namespace Pero.Core.Engine;

public sealed record SuppressedDiagnostic(Diagnostic Diagnostic, RuleId WinningRuleId);

public readonly record struct ScoredCandidateTrace(
    string Word,
    float TotalEnergy,
    float EditCost,
    float UnigramPrior,
    float BigramContext,
    float TrigramContext,
    float MorphologicalAgreement,
    float SessionBonus,
    float HeuristicConfidence,
    float TrajectoryPenalty = 0f,
    float LexicalFeaturePenalty = 0f);

public sealed record SpellCheckTrace(
    string Word,
    TextSpan Span,
    bool SkippedAsClaimed,
    bool SkippedAsNonNative,
    IReadOnlyList<ScoredCandidateTrace> Candidates);

public sealed record InspectedTokenMorphology(
    int DocumentIndex,
    MorphologicalEntry? Resolved,
    IReadOnlyList<MorphologicalEntry> Candidates);

public sealed record LanguageInitializationReport(
    LanguageMetadata Metadata,
    IReadOnlyList<EngineWarning> Warnings);
