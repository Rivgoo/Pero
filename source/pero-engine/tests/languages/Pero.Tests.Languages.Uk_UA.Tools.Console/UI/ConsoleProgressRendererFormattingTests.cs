using Pero.Languages.Uk_UA.Tools.Console.UI;
using Pero.Tests.Languages.Uk_UA.Tools.Console.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.UI;

[Collection(SequentialConsoleCollection.Name)]
public sealed class ConsoleProgressRendererFormattingTests
{
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(512L, "512 B")]
    [InlineData(1024L, "1.0 KB")]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(1_048_576L, "1.0 MB")]
    [InlineData(1_073_741_824L, "1.00 GB")]
    public void FormatBytes_FormatsAllMagnitudeTiersWithInvariantCulture(long bytes, string expected) =>
        ConsoleProgressRenderer.FormatBytes(bytes).Should().Be(expected);

    [Theory]
    [InlineData(-5, "00:00")]
    [InlineData(0, "00:00")]
    [InlineData(65, "01:05")]
    [InlineData(3661, "01:01:01")]
    public void FormatDuration_FormatsMinutesAndHoursAndClampsNegatives(int seconds, string expected) =>
        ConsoleProgressRenderer.FormatDuration(TimeSpan.FromSeconds(seconds)).Should().Be(expected);

    [Fact]
    public void FormatEtaWithMargin_HandlesNullShortAndSignificantMargins()
    {
        ConsoleProgressRenderer.FormatEtaWithMargin(null, TimeSpan.FromSeconds(5)).Should().Be("estimating...");
        ConsoleProgressRenderer.FormatEtaWithMargin(TimeSpan.FromSeconds(10), null).Should().Be("~00:10");
        ConsoleProgressRenderer.FormatEtaWithMargin(TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(500)).Should().Be("~00:10");
        ConsoleProgressRenderer.FormatEtaWithMargin(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2)).Should().Be("~00:10 (±00:02)");
    }

    [Fact]
    public void RenderAndComplete_UnderRedirectedOutput_ThrottlesSamePhaseAndHaltsAfterComplete()
    {
        TextWriter originalOut = System.Console.Out;
        using var writer = new StringWriter();

        try
        {
            System.Console.SetOut(writer);
            var renderer = new ConsoleProgressRenderer();

            var eta1 = new EtaEstimate(0.25d, 0.25d, 100d, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2),
                TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(1));

            // 1. First render emits line
            renderer.Render("Phase 1", "25 / 100", "100 B/s", eta1, force: false);
            // 2. Rapid non-forced same-phase render is throttled
            renderer.Render("Phase 1", "26 / 100", "101 B/s", eta1, force: false);
            // 3. Forced render bypasses throttle
            renderer.Render("Phase 1", "50 / 100", "110 B/s", eta1, force: true);
            // 4. Phase transition bypasses throttle
            renderer.Render("Phase 2", "10 / 20", "120 B/s", eta1, force: false);

            renderer.Complete();
            renderer.Complete(); // Idempotent

            // 5. Subsequent non-forced render after Complete is ignored
            renderer.Render("Phase 3", "1 / 1", "100 B/s", eta1, force: false);

            string[] lines = writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            lines.Should().HaveCount(3);
            lines[0].Should().Contain("Phase 1").And.Contain("25 / 100").And.Contain("Total ETA: ~00:06");
            lines[1].Should().Contain("Phase 1").And.Contain("50 / 100");
            lines[2].Should().Contain("Phase 2").And.Contain("10 / 20");
        }
        finally
        {
            System.Console.SetOut(originalOut);
        }
    }
}
