using Pero.Core.Observability;
using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline;

/// <summary>
/// Immutable, reusable, thread-safe execution pipeline compiled once per language pack.
/// Eliminates per-request pipeline construction and regex compilation overhead.
/// </summary>
public sealed class CompiledPipeline
{
    private readonly IReadOnlyList<IPipelineStage> _stages;

    internal CompiledPipeline(IReadOnlyList<IPipelineStage> stages)
    {
        ArgumentNullException.ThrowIfNull(stages);
        _stages = stages;
    }

    public IReadOnlyList<IPipelineStage> Stages => _stages;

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
}
