using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Engine.Pipeline.Stages;
using Pero.Engine.Structure;

namespace Pero.Engine.Pipeline;

/// <summary>
/// Immutable, reusable, thread-safe execution pipeline compiled once per language pack.
/// Supports both full execution and staged incremental sub-pipeline execution.
/// </summary>
public sealed class CompiledPipeline
{
    private readonly IReadOnlyList<IPipelineStage> _stages;
    private readonly int _documentStructureStageIndex;
    private readonly int _arbitrationStageIndex;

    internal CompiledPipeline(IReadOnlyList<IPipelineStage> stages)
    {
        ArgumentNullException.ThrowIfNull(stages);
        _stages = stages;

        _documentStructureStageIndex = -1;
        _arbitrationStageIndex = -1;

        bool hasCustom = false;
        bool hasDocAnalyzer = false;

        for (int i = 0; i < stages.Count; i++)
        {
            IPipelineStage stage = stages[i];
            switch (stage)
            {
                case PreTokenizationStage preTok:
                    PreTokenizer = preTok.PreTokenizer;
                    break;
                case DocumentStructureStage docStage:
                    _documentStructureStageIndex = i;
                    if (docStage.StructureBuilder is HierarchicalDocumentBuilder hBuilder)
                        BreakOptions = hBuilder.Options;
                    break;
                case PreSpellingAnalysisStage preSpell:
                    if (ContainsDocumentAnalyzer(preSpell.Components))
                        hasDocAnalyzer = true;
                    break;
                case PostSpellingAnalysisStage postSpell:
                    PostSpellingComponents = postSpell.Components;
                    if (ContainsDocumentAnalyzer(postSpell.Components))
                        hasDocAnalyzer = true;
                    break;
                case ArbitrationStage arbStage:
                    _arbitrationStageIndex = i;
                    Arbiter = arbStage.Arbiter;
                    break;
                case NormalizationStage:
                case LexingStage:
                case CompoundResolutionStage:
                case MorphologyStage:
                case SpellCheckStage:
                    break;
                default:
                    hasCustom = true;
                    break;
            }
        }

        HasCustomStagesOrDocAnalyzers = hasCustom || hasDocAnalyzer;
    }

    public IReadOnlyList<IPipelineStage> Stages => _stages;

    internal IPreTokenizer? PreTokenizer { get; }
    internal StructuralBreakOptions? BreakOptions { get; }
    internal IReadOnlyList<IAnalysisComponent> PostSpellingComponents { get; } = [];
    internal IDiagnosticArbiter? Arbiter { get; }
    internal bool HasCustomStagesOrDocAnalyzers { get; }

    internal bool SupportsMegaParagraphSentenceCaching =>
        !HasCustomStagesOrDocAnalyzers &&
        _documentStructureStageIndex >= 0 &&
        _arbitrationStageIndex > _documentStructureStageIndex &&
        Arbiter is not null;

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        using TelemetryScope totalScope = context.Telemetry.Measure("Pipeline.Total");

        for (int i = 0; i < _stages.Count; i++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            IPipelineStage stage = _stages[i];
            using TelemetryScope stageScope = context.Telemetry.Measure($"Stage.{stage.Name}");
            stage.Execute(context);
        }
    }

    internal void ExecuteThroughStructure(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        int endIndex = _documentStructureStageIndex >= 0 ? _documentStructureStageIndex : _stages.Count - 1;
        for (int i = 0; i <= endIndex; i++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            IPipelineStage stage = _stages[i];
            using TelemetryScope stageScope = context.Telemetry.Measure($"Stage.{stage.Name}");
            stage.Execute(context);
        }
    }

    internal void ExecuteAnalysisAfterStructureBeforeArbitration(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        int startIndex = _documentStructureStageIndex + 1;
        int endExclusive = _arbitrationStageIndex >= 0 ? _arbitrationStageIndex : _stages.Count;

        for (int i = startIndex; i < endExclusive; i++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            IPipelineStage stage = _stages[i];
            using TelemetryScope stageScope = context.Telemetry.Measure($"Stage.{stage.Name}");
            stage.Execute(context);
        }
    }

    private static bool ContainsDocumentAnalyzer(IReadOnlyList<IAnalysisComponent> components)
    {
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is IDocumentAnalyzer)
                return true;
        }

        return false;
    }
}
