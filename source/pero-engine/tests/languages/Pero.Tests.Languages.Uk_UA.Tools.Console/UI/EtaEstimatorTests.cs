using Pero.Languages.Uk_UA.Tools.Console.UI;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.UI;

public sealed class EtaEstimatorTests
{
    [Fact]
    public void ConstructorAndUpdate_EnforceGuards()
    {
        ((Action)(() => _ = new EtaEstimator(null!))).Should().ThrowExactly<ArgumentNullException>();

        var estimator = new EtaEstimator(new Dictionary<string, double>());
        ((Action)(() => _ = estimator.Update("  ", 1, 10))).Should().ThrowExactly<ArgumentException>();
    }

    [Fact]
    public void Update_AccumulatesWeightedPhasesClampsFractionsAndHandlesUnknownPhases()
    {
        var weights = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["PhaseA"] = 0.40d,
            ["PhaseB"] = 0.60d
        };

        var clock = new ManualTimeProvider();
        var estimator = new EtaEstimator(weights, clock);

        // Zero totalUnits yields fraction 0 and null ETA
        EtaEstimate zeroTotal = estimator.Update("PhaseA", 5, 0);
        zeroTotal.PhaseFraction.Should().Be(0d);
        zeroTotal.OverallFraction.Should().Be(0d);
        zeroTotal.PhaseRemaining.Should().BeNull();

        // Mid-phase progress
        EtaEstimate halfA = estimator.Update("PhaseA", 50, 100);
        halfA.PhaseFraction.Should().BeApproximately(0.5d, 1e-6);
        halfA.OverallFraction.Should().BeApproximately(0.20d, 1e-6);

        // Clamped over 100%
        EtaEstimate overA = estimator.Update("PhaseA", 150, 100);
        overA.PhaseFraction.Should().Be(1.0d);
        overA.OverallFraction.Should().BeApproximately(0.40d, 1e-6);

        // Transition to PhaseB preserves completed weight sum 0.40
        EtaEstimate halfB = estimator.Update("PhaseB", 25, 100);
        halfB.PhaseFraction.Should().BeApproximately(0.25d, 1e-6);
        halfB.OverallFraction.Should().BeApproximately(0.40d + (0.60d * 0.25d), 1e-6);

        // Unknown phase defaults weight to 0 while keeping accumulated total
        EtaEstimate unknown = estimator.Update("UnknownPhase", 10, 20);
        unknown.PhaseFraction.Should().BeApproximately(0.5d, 1e-6);
        unknown.OverallFraction.Should().Be(1.0d);
    }

    [Fact]
    public void Update_AfterSampleInterval_ComputesEmaSpeedAndValidEtaOrder()
    {
        var weights = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["Work"] = 1.0d
        };

        var clock = new ManualTimeProvider();
        var estimator = new EtaEstimator(weights, clock);
        estimator.Update("Work", 0, 1_000);

        clock.Advance(TimeSpan.FromMilliseconds(450));
        EtaEstimate mid = estimator.Update("Work", 250, 1_000);

        clock.Advance(TimeSpan.FromMilliseconds(450));
        EtaEstimate later = estimator.Update("Work", 500, 1_000);

        later.ThroughputUnitsPerSecond.Should().BeGreaterThan(0d);
        later.PhaseRemaining.Should().NotBeNull();
        later.PhaseUncertainty.Should().NotBeNull();
        later.TotalRemaining.Should().NotBeNull();
        later.TotalUncertainty.Should().NotBeNull();
        later.TotalRemaining!.Value.Should().BeGreaterThanOrEqualTo(later.PhaseRemaining!.Value);
        later.TotalElapsed.Should().BeGreaterThan(mid.TotalElapsed);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _ticks = TimeSpan.TicksPerSecond * 100;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan delta) => _ticks += delta.Ticks;
    }
}
