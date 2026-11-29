using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Pero.Core.Observability;

/// <summary>
/// Stack-only allocation-free timing scope that executes zero syscalls when telemetry is disabled.
/// </summary>
public readonly ref struct TelemetryScope
{
    private readonly ITelemetryCollector? _collector;
    private readonly string? _metricName;
    private readonly long _startTimestamp;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TelemetryScope(ITelemetryCollector? collector, string metricName)
    {
        if (collector is { IsEnabled: true })
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(metricName);
            _collector = collector;
            _metricName = metricName;
            _startTimestamp = Stopwatch.GetTimestamp();
        }
        else
        {
            _collector = null;
            _metricName = null;
            _startTimestamp = 0;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose()
    {
        if (_collector is not null && _metricName is not null)
        {
            double elapsedMs = Stopwatch.GetElapsedTime(_startTimestamp).TotalMilliseconds;
            _collector.Record(_metricName, elapsedMs);
        }
    }
}
