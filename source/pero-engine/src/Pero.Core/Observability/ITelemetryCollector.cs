namespace Pero.Core.Observability;

public interface ITelemetryCollector
{
    bool IsEnabled { get; }

    TelemetryScope Measure(string metricName);

    void Record(string metricName, double elapsedMilliseconds);

    void IncrementCounter(string counterName, long delta = 1);

    TelemetrySnapshot CreateSnapshot();
}
