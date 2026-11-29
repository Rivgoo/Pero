using Pero.Languages.Uk_UA.Tools.Console.Services;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services;

public sealed class SystemMemoryDetectorTests
{
    [Fact]
    public void Detect_ReturnsValidPositiveMemoryAndProcessorBounds()
    {
        SystemMemoryProfile profile = SystemMemoryDetector.Detect();

        profile.TotalAvailableBytes.Should().BeGreaterThan(0L);
        profile.ProcessorCount.Should().Be(Environment.ProcessorCount);

        int maxExpectedMb = Environment.Is64BitProcess ? 4_096 : 768;
        profile.RecommendedSpillBudgetMb.Should().BeInRange(512, maxExpectedMb);
    }
}
