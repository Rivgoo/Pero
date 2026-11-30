using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline.Stages;

public sealed class ArbitrationStage : IPipelineStage
{
    private readonly IDiagnosticArbiter _arbiter;

    public ArbitrationStage(IDiagnosticArbiter arbiter)
    {
        ArgumentNullException.ThrowIfNull(arbiter);
        _arbiter = arbiter;
    }

    internal IDiagnosticArbiter Arbiter => _arbiter;

    public string Name => "Arbitration";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ArbitrationOutcome outcome = _arbiter.Resolve(
            context.Document,
            context.RawDiagnostics,
            context.RuleCatalog,
            context.Profile,
            context.IsInspectionMode,
            context.AddWarning,
            context.CancellationToken);

        context.FinalDiagnostics = outcome.Accepted;
        context.SuppressedDiagnostics = outcome.Suppressed;
    }
}
