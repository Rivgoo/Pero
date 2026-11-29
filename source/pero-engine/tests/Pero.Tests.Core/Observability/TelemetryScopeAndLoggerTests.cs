using Pero.Core.Observability;

namespace Pero.Tests.Core.Observability;

public sealed class TelemetryScopeAndLoggerTests
{
    private sealed class SpyTelemetryCollector(bool isEnabled) : ITelemetryCollector
    {
        public bool IsEnabled => isEnabled;
        public List<(string Metric, double ElapsedMs)> Recorded { get; } = [];

        public TelemetryScope Measure(string metricName) => new(this, metricName);
        public void Record(string metricName, double elapsedMilliseconds) => Recorded.Add((metricName, elapsedMilliseconds));
        public void IncrementCounter(string counterName, long delta = 1) { }
        public TelemetrySnapshot CreateSnapshot() => new(new Dictionary<string, double>(), new Dictionary<string, long>());
    }

    [Fact]
    public void TelemetryScope_SkipsDisabledOrNullCollectors_AndRecordsEnabledScopes()
    {
        using (var nullScope = new TelemetryScope(null, "Stage.Ignored"))
        {
        }

        var disabledCollector = new SpyTelemetryCollector(isEnabled: false);
        using (var disabledScope = new TelemetryScope(disabledCollector, "Stage.Disabled"))
        {
        }
        disabledCollector.Recorded.Should().BeEmpty();

        var enabledCollector = new SpyTelemetryCollector(isEnabled: true);
        using (var activeScope = new TelemetryScope(enabledCollector, "Stage.Active"))
        {
        }

        enabledCollector.Recorded.Should().ContainSingle();
        enabledCollector.Recorded[0].Metric.Should().Be("Stage.Active");
        enabledCollector.Recorded[0].ElapsedMs.Should().BeGreaterThanOrEqualTo(0d);
    }

    [Fact]
    public void TelemetryScope_WhenEnabledAndBlankMetric_ThrowsArgumentException()
    {
        var enabledCollector = new SpyTelemetryCollector(isEnabled: true);
        Action act = () =>
        {
            using var scope = new TelemetryScope(enabledCollector, "   ");
        };

        act.Should().ThrowExactly<ArgumentException>().WithParameterName("metricName");
    }

    [Fact]
    public void NullPeroLogger_NeverEnablesLogging()
    {
        foreach (PeroLogLevel level in Enum.GetValues<PeroLogLevel>())
            NullPeroLogger.Instance.IsEnabled(level).Should().BeFalse();

        Action logAct = () => NullPeroLogger.Instance.Log(PeroLogLevel.Error, "Cat", "Evt", "Msg", new InvalidOperationException());
        logAct.Should().NotThrow();
    }
}
