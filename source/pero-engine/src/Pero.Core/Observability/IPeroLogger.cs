namespace Pero.Core.Observability;

/// <summary>
/// Lightweight, zero-dependency structured logging port suitable for WASM, CLI, IDE, and Server hosts.
/// </summary>
public interface IPeroLogger
{
    bool IsEnabled(PeroLogLevel level);

    void Log(
        PeroLogLevel level,
        string category,
        string eventCode,
        string message,
        Exception? exception = null);
}
