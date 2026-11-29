using System.Globalization;

namespace Pero.Languages.Uk_UA.Tools.Console.UI;

/// <summary>
/// Thread-safe, flicker-free terminal progress dashboard rendering weighted phase bars,
/// real-time throughput, managed RAM footprint, elapsed time, and stabilized ETA (± margin).
/// Automatically degrades to periodic timestamped lines when console output is redirected.
/// </summary>
public sealed class ConsoleProgressRenderer
{
    private const int BarWidth = 28;
    private const long MinRenderIntervalMs = 200;
    private const long RedirectedLogIntervalMs = 2_000;

    private readonly Lock _syncRoot = new();
    private int _panelTopRow = -1;
    private int _renderedLineCount;
    private long _lastRenderTickMs;
    private string? _lastPhaseHeader;
    private bool _finished;

    public void Render(
        string phaseHeader,
        string unitsSummary,
        string metricsLine,
        EtaEstimate eta,
        bool force = false)
    {
        lock (_syncRoot)
        {
            if (_finished && !force)
                return;

            long now = Environment.TickCount64;
            bool phaseChanged = !string.Equals(_lastPhaseHeader, phaseHeader, StringComparison.Ordinal);

            if (System.Console.IsOutputRedirected)
            {
                if (!force && !phaseChanged && now - _lastRenderTickMs < RedirectedLogIntervalMs)
                    return;

                _lastPhaseHeader = phaseHeader;
                _lastRenderTickMs = now;

                string etaText = FormatEtaWithMargin(eta.TotalRemaining, eta.TotalUncertainty);
                System.Console.WriteLine(
                    $"[{FormatDuration(eta.TotalElapsed)}] {phaseHeader} | " +
                    $"Overall {eta.OverallFraction * 100d:F1}% | " +
                    $"Phase {eta.PhaseFraction * 100d:F1}% ({unitsSummary}) | {metricsLine} | Total ETA: {etaText}");
                return;
            }

            if (!force && !phaseChanged && now - _lastRenderTickMs < MinRenderIntervalMs)
                return;

            _lastPhaseHeader = phaseHeader;
            _lastRenderTickMs = now;

            int maxWidth = GetSafeMaxLineWidth();
            string overallBar = BuildBar(eta.OverallFraction);
            string phaseBar = BuildBar(eta.PhaseFraction);
            string phaseEta = FormatEtaWithMargin(eta.PhaseRemaining, eta.PhaseUncertainty);
            string totalEta = FormatEtaWithMargin(eta.TotalRemaining, eta.TotalUncertainty);

            string[] lines =
            [
                new string('-', Math.Min(80, maxWidth)),
                $" {phaseHeader}",
                $" Overall:  [{overallBar}] {eta.OverallFraction * 100d,5:F1}%",
                $" Phase:    [{phaseBar}] {eta.PhaseFraction * 100d,5:F1}%  ({unitsSummary})",
                $" Metrics:  {metricsLine}",
                $" Time:     Elapsed {FormatDuration(eta.TotalElapsed)}  |  Phase ETA: {phaseEta}  |  Total ETA: {totalEta}",
                " Press [Ctrl+C] to cancel safely and clean temporary files...",
                new string('-', Math.Min(80, maxWidth))
            ];

            WritePanelLines(lines, maxWidth);
        }
    }

    public void Complete()
    {
        lock (_syncRoot)
        {
            if (_finished)
                return;

            _finished = true;

            if (!System.Console.IsOutputRedirected && _renderedLineCount > 0)
            {
                try
                {
                    int targetRow = Math.Min(_panelTopRow + _renderedLineCount, Math.Max(0, System.Console.BufferHeight - 1));
                    System.Console.SetCursorPosition(0, targetRow);
                }
                catch (IOException)
                {
                }
                catch (ArgumentOutOfRangeException)
                {
                }

                System.Console.WriteLine();
            }
        }
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024L)
            return string.Create(CultureInfo.InvariantCulture, $"{bytes} B");

        double kb = bytes / 1024d;
        if (kb < 1024d)
            return string.Create(CultureInfo.InvariantCulture, $"{kb:F1} KB");

        double mb = kb / 1024d;
        if (mb < 1024d)
            return string.Create(CultureInfo.InvariantCulture, $"{mb:F1} MB");

        double gb = mb / 1024d;
        return string.Create(CultureInfo.InvariantCulture, $"{gb:F2} GB");
    }

    public static string FormatDuration(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero)
            duration = TimeSpan.Zero;

        return duration.TotalHours >= 1d
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalHours:D2}:{duration.Minutes:D2}:{duration.Seconds:D2}")
            : string.Create(CultureInfo.InvariantCulture, $"{duration.Minutes:D2}:{duration.Seconds:D2}");
    }

    public static string FormatEtaWithMargin(TimeSpan? remaining, TimeSpan? margin)
    {
        if (!remaining.HasValue)
            return "estimating...";

        string baseText = $"~{FormatDuration(remaining.Value)}";
        if (!margin.HasValue || margin.Value < TimeSpan.FromSeconds(1))
            return baseText;

        return $"{baseText} (±{FormatDuration(margin.Value)})";
    }

    private void WritePanelLines(string[] lines, int maxWidth)
    {
        try
        {
            if (_panelTopRow < 0)
                _panelTopRow = System.Console.CursorTop;

            int bufferHeight = System.Console.BufferHeight;
            if (_panelTopRow + lines.Length >= bufferHeight)
            {
                // Scroll safely once to keep panel intact inside visible buffer
                int overflow = (_panelTopRow + lines.Length) - bufferHeight + 1;
                for (int s = 0; s < overflow; s++)
                    System.Console.WriteLine();

                _panelTopRow = Math.Max(0, bufferHeight - lines.Length - 1);
            }

            System.Console.SetCursorPosition(0, _panelTopRow);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length > maxWidth)
                    line = line[..maxWidth];

                if (line.Length < maxWidth)
                    line = line.PadRight(maxWidth);

                System.Console.WriteLine(line);
            }

            _renderedLineCount = lines.Length;
        }
        catch (IOException)
        {
            foreach (string line in lines)
                System.Console.WriteLine(line);
        }
        catch (ArgumentOutOfRangeException)
        {
            foreach (string line in lines)
                System.Console.WriteLine(line);
        }
    }

    private static string BuildBar(double fraction)
    {
        double clamped = Math.Clamp(fraction, 0d, 1d);
        int filled = (int)Math.Round(clamped * BarWidth);
        return string.Concat(new string('█', filled), new string('░', BarWidth - filled));
    }

    private static int GetSafeMaxLineWidth()
    {
        try
        {
            return Math.Clamp(System.Console.WindowWidth - 2, 60, 120);
        }
        catch (IOException)
        {
            return 80;
        }
    }
}
