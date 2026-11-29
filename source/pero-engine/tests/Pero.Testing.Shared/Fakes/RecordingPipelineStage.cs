using Pero.Core.Pipeline;

namespace Pero.Testing.Shared.Fakes;

/// <summary>
/// Spy <see cref="IPipelineStage"/> recording execution ordering and invoking optional context actions.
/// </summary>
public sealed class RecordingPipelineStage : IPipelineStage
{
    private readonly IList<string> _executionLog;
    private readonly Action<IPipelineContext>? _onExecute;

    public RecordingPipelineStage(
        string name,
        IList<string> executionLog,
        Action<IPipelineContext>? onExecute = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(executionLog);

        Name = name;
        _executionLog = executionLog;
        _onExecute = onExecute;
    }

    public string Name { get; }

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _executionLog.Add(Name);
        _onExecute?.Invoke(context);
    }
}
