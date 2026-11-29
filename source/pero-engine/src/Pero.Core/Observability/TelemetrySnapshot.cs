namespace Pero.Core.Observability;

public sealed record TelemetrySnapshot(
    IReadOnlyDictionary<string, double> TimingsMs,
    IReadOnlyDictionary<string, long> Counters);
