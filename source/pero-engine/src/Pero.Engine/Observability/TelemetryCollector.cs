using System.Runtime.InteropServices;
using Pero.Core.Observability;

namespace Pero.Engine.Observability;

/// <summary>
/// Thread-confined, per-request telemetry collector avoiding concurrent dictionary locks and closure allocations.
/// </summary>
public sealed class TelemetryCollector : ITelemetryCollector
{
    private readonly Dictionary<string, double> _timings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _counters = new(StringComparer.Ordinal);

    public bool IsEnabled => true;

    public TelemetryScope Measure(string metricName) => new(this, metricName);

    public void Record(string metricName, double elapsedMilliseconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(metricName);

        ref double existing = ref CollectionsMarshal.GetValueRefOrAddDefault(_timings, metricName, out _);
        existing += elapsedMilliseconds;
    }

    public void IncrementCounter(string counterName, long delta = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(counterName);

        ref long existing = ref CollectionsMarshal.GetValueRefOrAddDefault(_counters, counterName, out _);
        existing += delta;
    }

    public TelemetrySnapshot CreateSnapshot() =>
        new(
            new Dictionary<string, double>(_timings, StringComparer.Ordinal),
            new Dictionary<string, long>(_counters, StringComparer.Ordinal));
}
