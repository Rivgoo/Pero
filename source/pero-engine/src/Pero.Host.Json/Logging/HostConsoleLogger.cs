using Pero.Core.Observability;

namespace Pero.Host.Json.Logging;

/// <summary>
/// Lightweight host console logger forwarding warning/error diagnostics by default
/// and trace/debug telemetry when runtime debug logging is enabled.
/// </summary>
public sealed class HostConsoleLogger : IPeroLogger
{
    private volatile bool _debugEnabled;

    public bool IsEnabled(PeroLogLevel level) =>
        level >= PeroLogLevel.Warning || (_debugEnabled && level >= PeroLogLevel.Debug);

    public void SetDebugEnabled(bool enabled) =>
        _debugEnabled = enabled;

    public void Log(
        PeroLogLevel level,
        string category,
        string eventCode,
        string message,
        Exception? exception = null)
    {
        if (!IsEnabled(level))
            return;

        string line = exception is null
            ? $"[Pero:{level}] [{category}] [{eventCode}] {message}"
            : $"[Pero:{level}] [{category}] [{eventCode}] {message} | {exception.GetType().Name}: {exception.Message}";

        if (level >= PeroLogLevel.Error)
            Console.Error.WriteLine(line);
        else
            Console.WriteLine(line);
    }
}
