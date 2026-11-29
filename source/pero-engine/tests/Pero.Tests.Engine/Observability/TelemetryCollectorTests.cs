using Pero.Core.Observability;
using Pero.Engine.Observability;

namespace Pero.Tests.Engine.Observability;

public sealed class TelemetryCollectorTests
{
    [Fact]
    public void TelemetryCollector_AccumulatesTimingsAndCounters_AndProducesDetachedSnapshots()
    {
        var collector = new TelemetryCollector();
        collector.IsEnabled.Should().BeTrue();

        using (collector.Measure("Stage.Lexing"))
        {
        }

        collector.Record("Stage.Lexing", 1.25d);
        collector.Record("Stage.Lexing", 2.75d);
        collector.IncrementCounter("Counters.Tokens", 10);
        collector.IncrementCounter("Counters.Tokens", 5);

        TelemetrySnapshot snap1 = collector.CreateSnapshot();
        snap1.TimingsMs["Stage.Lexing"].Should().BeGreaterThanOrEqualTo(4.0d);
        snap1.Counters["Counters.Tokens"].Should().Be(15L);

        // Further mutation must not alter snap1
        collector.IncrementCounter("Counters.Tokens", 100);
        snap1.Counters["Counters.Tokens"].Should().Be(15L);
    }

    [Fact]
    public void NullTelemetryCollector_NeverEnablesTrackingAndReturnsEmptySnapshot()
    {
        NullTelemetryCollector nullCollector = NullTelemetryCollector.Instance;
        nullCollector.IsEnabled.Should().BeFalse();

        using (nullCollector.Measure("Ignored"))
        {
        }

        nullCollector.Record("Ignored", 5.0d);
        nullCollector.IncrementCounter("Ignored", 42);

        TelemetrySnapshot snapshot = nullCollector.CreateSnapshot();
        snapshot.TimingsMs.Should().BeEmpty();
        snapshot.Counters.Should().BeEmpty();
    }
}
