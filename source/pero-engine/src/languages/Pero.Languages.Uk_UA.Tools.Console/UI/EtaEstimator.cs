namespace Pero.Languages.Uk_UA.Tools.Console.UI;

public readonly record struct EtaEstimate(
    double PhaseFraction,
    double OverallFraction,
    double ThroughputUnitsPerSecond,
    TimeSpan TotalElapsed,
    TimeSpan PhaseElapsed,
    TimeSpan? PhaseRemaining,
    TimeSpan? PhaseUncertainty,
    TimeSpan? TotalRemaining,
    TimeSpan? TotalUncertainty);

/// <summary>
/// Phase-normalized Exponential Moving Average (EMA) throughput estimator producing stabilized
/// remaining-time predictions with empirical ± uncertainty confidence margins.
/// </summary>
public sealed class EtaEstimator
{
    private const double EmaAlpha = 0.25d;
    private const double WarmupSeconds = 3.0d;
    private const int SpeedWindowSize = 12;
    private const double MinSampleIntervalSeconds = 0.20d;

    private readonly IReadOnlyDictionary<string, double> _phaseWeights;
    private readonly TimeProvider _timeProvider;
    private readonly double[] _recentSpeeds = new double[SpeedWindowSize];
    private readonly long _pipelineStartTimestamp;

    private string? _activePhaseKey;
    private long _phaseStartTimestamp;
    private long _lastSampleTimestamp;
    private long _lastSampleUnits;
    private double _emaSpeed;
    private double _completedWeightSum;
    private double _activePhaseWeight;
    private int _sampleCount;

    public EtaEstimator(IReadOnlyDictionary<string, double> phaseWeights, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(phaseWeights);
        _phaseWeights = phaseWeights;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _pipelineStartTimestamp = _timeProvider.GetTimestamp();
    }

    public EtaEstimate Update(string phaseKey, long processedUnits, long totalUnits)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phaseKey);

        long now = _timeProvider.GetTimestamp();
        if (!string.Equals(_activePhaseKey, phaseKey, StringComparison.Ordinal))
            TransitionToPhase(phaseKey, now);

        TimeSpan totalElapsed = _timeProvider.GetElapsedTime(_pipelineStartTimestamp, now);
        TimeSpan phaseElapsed = _timeProvider.GetElapsedTime(_phaseStartTimestamp, now);

        double phaseFraction = totalUnits > 0
            ? Math.Clamp((double)processedUnits / totalUnits, 0d, 1d)
            : 0d;

        double dtSample = _timeProvider.GetElapsedTime(_lastSampleTimestamp, now).TotalSeconds;
        long duSample = processedUnits - _lastSampleUnits;

        if (dtSample >= MinSampleIntervalSeconds && duSample > 0)
        {
            double instSpeed = duSample / dtSample;
            _emaSpeed = _sampleCount == 0
                ? instSpeed
                : (EmaAlpha * instSpeed) + ((1d - EmaAlpha) * _emaSpeed);

            _recentSpeeds[_sampleCount % SpeedWindowSize] = instSpeed;
            _sampleCount++;
            _lastSampleTimestamp = now;
            _lastSampleUnits = processedUnits;
        }

        double effectiveSpeed = ComputeEffectiveSpeed(processedUnits, phaseElapsed.TotalSeconds);
        double overallFraction = Math.Clamp(_completedWeightSum + (_activePhaseWeight * phaseFraction), 0d, 1d);

        TimeSpan? phaseRemaining = null;
        TimeSpan? phaseUncertainty = null;

        if (totalUnits > 0 && processedUnits < totalUnits && effectiveSpeed > 0d && phaseElapsed.TotalSeconds >= 0.4d)
        {
            double remSeconds = (totalUnits - processedUnits) / effectiveSpeed;
            double cv = ComputeUncertaintyFraction(phaseElapsed.TotalSeconds);
            double marginSeconds = Math.Max(1d, remSeconds * cv);

            phaseRemaining = TimeSpan.FromSeconds(remSeconds);
            phaseUncertainty = TimeSpan.FromSeconds(marginSeconds);
        }

        TimeSpan? totalRemaining = null;
        TimeSpan? totalUncertainty = null;

        if (overallFraction is > 0.02d and < 1.0d && totalElapsed.TotalSeconds >= 0.8d)
        {
            double remainingWeight = Math.Max(0d, 1d - overallFraction);
            double estTotalRemSec = phaseRemaining.HasValue && _activePhaseWeight > 0d
                ? (totalElapsed.TotalSeconds * (remainingWeight / overallFraction) +
                   phaseRemaining.Value.TotalSeconds * (remainingWeight / Math.Max(_activePhaseWeight * (1d - phaseFraction), 0.05d))) * 0.5d
                : totalElapsed.TotalSeconds * (remainingWeight / overallFraction);

            if (phaseRemaining.HasValue && estTotalRemSec < phaseRemaining.Value.TotalSeconds)
                estTotalRemSec = phaseRemaining.Value.TotalSeconds;

            double cv = ComputeUncertaintyFraction(totalElapsed.TotalSeconds);
            double totalMarginSec = Math.Max(1d, estTotalRemSec * Math.Clamp(cv * 1.25d, 0.08d, 0.40d));

            totalRemaining = TimeSpan.FromSeconds(estTotalRemSec);
            totalUncertainty = TimeSpan.FromSeconds(totalMarginSec);
        }

        return new EtaEstimate(
            phaseFraction,
            overallFraction,
            effectiveSpeed,
            totalElapsed,
            phaseElapsed,
            phaseRemaining,
            phaseUncertainty,
            totalRemaining,
            totalUncertainty);
    }

    private void TransitionToPhase(string nextPhaseKey, long now)
    {
        if (_activePhaseKey is not null)
            _completedWeightSum += _activePhaseWeight;

        _activePhaseKey = nextPhaseKey;
        _activePhaseWeight = _phaseWeights.TryGetValue(nextPhaseKey, out double weight) ? weight : 0d;
        _phaseStartTimestamp = now;
        _lastSampleTimestamp = now;
        _lastSampleUnits = 0;
        _emaSpeed = 0d;
        _sampleCount = 0;
        Array.Clear(_recentSpeeds);
    }

    private double ComputeEffectiveSpeed(long processedUnits, double phaseElapsedSeconds)
    {
        if (phaseElapsedSeconds <= 0.01d || processedUnits <= 0)
            return 0d;

        double cumulativeMean = processedUnits / phaseElapsedSeconds;
        if (_sampleCount < 2 || _emaSpeed <= 0d)
            return cumulativeMean;

        double blend = Math.Clamp(phaseElapsedSeconds / WarmupSeconds, 0d, 1d);
        return (blend * _emaSpeed) + ((1d - blend) * cumulativeMean);
    }

    private double ComputeUncertaintyFraction(double elapsedSeconds)
    {
        int count = Math.Min(_sampleCount, SpeedWindowSize);
        if (count < 4 || elapsedSeconds < WarmupSeconds)
            return 0.25d;

        double sum = 0d;
        for (int i = 0; i < count; i++)
            sum += _recentSpeeds[i];

        double mean = sum / count;
        if (mean <= 0d)
            return 0.25d;

        double sqDiffSum = 0d;
        for (int i = 0; i < count; i++)
        {
            double d = _recentSpeeds[i] - mean;
            sqDiffSum += d * d;
        }

        double stdDev = Math.Sqrt(sqDiffSum / count);
        double cv = stdDev / mean;
        return Math.Clamp(cv * 1.5d, 0.05d, 0.35d);
    }
}
