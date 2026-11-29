using System.Collections.Frozen;
using Pero.Core.Observability;

namespace Pero.Engine.Observability;

public sealed class NullTelemetryCollector : ITelemetryCollector
{
    private static readonly TelemetrySnapshot _emptySnapshot =
        new(FrozenDictionary<string, double>.Empty, FrozenDictionary<string, long>.Empty);

    private NullTelemetryCollector()
    {
    }

    public static NullTelemetryCollector Instance { get; } = new();

    public bool IsEnabled => false;

    public TelemetryScope Measure(string metricName) => default;

    public void Record(string metricName, double elapsedMilliseconds)
    {
    }

    public void IncrementCounter(string counterName, long delta = 1)
    {
    }

    public TelemetrySnapshot CreateSnapshot() => _emptySnapshot;
}
