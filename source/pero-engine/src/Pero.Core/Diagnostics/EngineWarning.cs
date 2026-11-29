namespace Pero.Core.Diagnostics;

/// <summary>
/// Non-fatal operational or degraded-mode notice attached to initialization or analysis reports.
/// </summary>
public sealed record EngineWarning
{
    public EngineWarning(string code, string message, string? component = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        Code = code;
        Message = message;
        Component = component;
    }

    public string Code { get; }
    public string Message { get; }
    public string? Component { get; }
}
