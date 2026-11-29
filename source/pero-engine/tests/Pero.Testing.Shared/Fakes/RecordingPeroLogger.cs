using Pero.Core.Observability;

namespace Pero.Testing.Shared.Fakes;

public sealed record PeroLogRecord(
    PeroLogLevel Level,
    string Category,
    string EventCode,
    string Message,
    Exception? Exception);

/// <summary>
/// Thread-safe spy <see cref="IPeroLogger"/> capturing structured log events for observability tests.
/// </summary>
public sealed class RecordingPeroLogger : IPeroLogger
{
    private readonly PeroLogLevel _minLevel;
    private readonly Lock _syncRoot = new();
    private readonly List<PeroLogRecord> _entries = [];

    public RecordingPeroLogger(PeroLogLevel minLevel = PeroLogLevel.Trace) =>
        _minLevel = minLevel;

    public IReadOnlyList<PeroLogRecord> Entries
    {
        get
        {
            lock (_syncRoot)
                return [.. _entries];
        }
    }

    public bool IsEnabled(PeroLogLevel level) => level >= _minLevel;

    public void Log(
        PeroLogLevel level,
        string category,
        string eventCode,
        string message,
        Exception? exception = null)
    {
        if (!IsEnabled(level))
            return;

        lock (_syncRoot)
            _entries.Add(new PeroLogRecord(level, category, eventCode, message, exception));
    }

    public bool HasEvent(string eventCode)
    {
        lock (_syncRoot)
            return _entries.Exists(e => string.Equals(e.EventCode, eventCode, StringComparison.Ordinal));
    }

    public IReadOnlyList<PeroLogRecord> GetByLevel(PeroLogLevel level)
    {
        lock (_syncRoot)
            return _entries.Where(e => e.Level == level).ToArray();
    }

    public void Clear()
    {
        lock (_syncRoot)
            _entries.Clear();
    }
}
