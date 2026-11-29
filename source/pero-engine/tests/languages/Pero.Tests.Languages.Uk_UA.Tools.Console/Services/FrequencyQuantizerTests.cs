using Pero.Languages.Uk_UA.Tools.Console.Constants;
using Pero.Languages.Uk_UA.Tools.Console.Services;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services;

public sealed class FrequencyQuantizerTests
{
    private readonly FrequencyQuantizer _quantizer = new();

    [Fact]
    public void Quantize_WhenNullEmptyOrNonPositive_BehavesAsContracted()
    {
        ((Action)(() => _ = _quantizer.Quantize(null!))).Should().ThrowExactly<ArgumentNullException>();

        _quantizer.Quantize(new Dictionary<string, long>()).Should().BeEmpty();

        var zeros = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        {
            ["нуль"] = 0L,
            ["мінус"] = -5L
        };
        _quantizer.Quantize(zeros).Should().BeEmpty();
    }

    [Fact]
    public void Quantize_PositiveCounts_ScalesLogarithmicallyMonotonicallyIntoBucket1Through31()
    {
        var raw = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        {
            ["рідкісне"] = 1L,
            ["середнє"] = 100L,
            ["часте"] = 10_000L,
            ["максимум"] = 1_000_000L
        };

        Dictionary<string, byte> quantized = _quantizer.Quantize(raw);

        quantized.Should().HaveCount(4);
        quantized.Comparer.Should().Be(StringComparer.OrdinalIgnoreCase);

        quantized["максимум"].Should().Be(AppConstants.MaxFrequencyBucket);
        quantized["рідкісне"].Should().BeInRange(1, AppConstants.MaxFrequencyBucket);
        quantized["середнє"].Should().BeGreaterThanOrEqualTo(quantized["рідкісне"]);
        quantized["часте"].Should().BeGreaterThanOrEqualTo(quantized["середнє"]);
        quantized["максимум"].Should().BeGreaterThanOrEqualTo(quantized["часте"]);

        double logMax = Math.Log(1_000_000L + 1d);
        byte expectedMedium = (byte)Math.Clamp(
            Math.Round((Math.Log(100L + 1d) / logMax) * AppConstants.MaxFrequencyBucket),
            1d,
            AppConstants.MaxFrequencyBucket);

        quantized["середнє"].Should().Be(expectedMedium);
    }
}
