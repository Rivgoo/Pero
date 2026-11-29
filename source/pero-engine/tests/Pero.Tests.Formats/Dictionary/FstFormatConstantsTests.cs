using Pero.Formats.Dictionary;

namespace Pero.Tests.Formats.Dictionary;

public sealed class FstFormatConstantsTests
{
    [Fact]
    public void Constants_MatchBinaryFormatV2Specification()
    {
        FstFormatConstants.MagicNumber.Should().Be(0x5045524Fu);
        FstFormatConstants.FormatVersion.Should().Be(2);
        FstFormatConstants.LanguageTagFieldBytes.Should().Be(16);
        FstFormatConstants.HeaderSizeBytes.Should().Be(58);
        FstFormatConstants.ForwardArcStrideBytes.Should().Be(6);
        FstFormatConstants.LemmaArcStrideBytes.Should().Be(6);
        FstFormatConstants.MaxRulesCount.Should().Be(ushort.MaxValue);
        FstFormatConstants.MaxReverseRulesCount.Should().Be(ushort.MaxValue);
        FstFormatConstants.MaxParadigmsCount.Should().Be(ushort.MaxValue);
        FstFormatConstants.MaxSuffixLength.Should().Be(byte.MaxValue);
        FstFormatConstants.MaxCutLength.Should().Be(byte.MaxValue);
        FstFormatConstants.MaxNodeArcCount.Should().Be(byte.MaxValue);
    }

    [Fact]
    public void NodeFlags_DefineDistinctBitMasks()
    {
        ((byte)FstNodeFlags.None).Should().Be(0);
        ((byte)FstNodeFlags.IsFinal).Should().Be(1);
        ((byte)FstNodeFlags.HasPayload).Should().Be(2);
        (FstNodeFlags.IsFinal | FstNodeFlags.HasPayload).Should().Be((FstNodeFlags)3);
    }
}
