using System.Buffers.Binary;
using Pero.Formats.Headers;
using Pero.Formats.Ngrams;

namespace Pero.Tests.Formats.Ngrams;

public sealed class NgramBinaryHeaderV2Tests
{
    [Fact]
    public void NgramFormatConstants_MatchFormatV2Specification()
    {
        NgramFormatConstants.MagicNumber.Should().Be(0x4E47524Du);
        NgramFormatConstants.FormatVersion.Should().Be(2);
        NgramFormatConstants.LanguageTagFieldBytes.Should().Be(16);
        NgramFormatConstants.BucketCount.Should().Be(65_537);
        NgramFormatConstants.HeaderSizeBytes.Should().Be(34);
        NgramFormatConstants.DefaultMaxLogCount.Should().Be(16.11d);
    }

    [Fact]
    public void Constructor_ValidatesLanguageAndNonNegativeCounts()
    {
        var zeroCounts = new NgramBinaryHeaderV2("uk-UA", 0, 0, 0);
        zeroCounts.BigramCount.Should().Be(0);
        zeroCounts.TrigramCount.Should().Be(0);

        ((Action)(() => _ = new NgramBinaryHeaderV2(null!, 0, 0, 0)))
            .Should().ThrowExactly<ArgumentNullException>().WithParameterName("languageCode");

        ((Action)(() => _ = new NgramBinaryHeaderV2(" ", 0, 0, 0)))
            .Should().ThrowExactly<ArgumentException>().WithParameterName("languageCode");

        ((Action)(() => _ = new NgramBinaryHeaderV2("uk-UA", -1, 0, 0)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName("bigramCount");

        ((Action)(() => _ = new NgramBinaryHeaderV2("uk-UA", 0, -1, 0)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName("trigramCount");
    }

    [Fact]
    public void WriteTo_ProducesExact34ByteLittleEndianLayout_AndRoundTripsSpanAndStream()
    {
        var expected = new NgramBinaryHeaderV2("uk-UA", int.MaxValue, 1_234_567, 0xDEADBEEFu);
        byte[] buffer = new byte[NgramFormatConstants.HeaderSizeBytes];
        expected.WriteTo(buffer);

        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(0, 4)).Should().Be(NgramFormatConstants.MagicNumber);
        BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(4, 2)).Should().Be(NgramFormatConstants.FormatVersion);
        buffer.AsSpan(6, 5).ToArray().Should().Equal("uk-UA"u8.ToArray());
        BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(22, 4)).Should().Be(int.MaxValue);
        BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(26, 4)).Should().Be(1_234_567);
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(30, 4)).Should().Be(0xDEADBEEFu);

        HeaderParseOutcome<NgramBinaryHeaderV2> spanOutcome = NgramBinaryHeaderV2.ReadFrom(buffer);
        spanOutcome.IsSuccess.Should().BeTrue();
        spanOutcome.Status.Should().Be(HeaderParseStatus.Success);
        spanOutcome.FoundMagic.Should().Be(NgramFormatConstants.MagicNumber);
        spanOutcome.FoundVersion.Should().Be(NgramFormatConstants.FormatVersion);
        spanOutcome.Header.Should().Be(expected);

        using var stream = new MemoryStream();
        expected.WriteTo(stream);
        stream.Write("PAYLOAD"u8);
        stream.Position = 0;

        HeaderParseOutcome<NgramBinaryHeaderV2> streamOutcome = NgramBinaryHeaderV2.ReadFrom(stream);
        streamOutcome.IsSuccess.Should().BeTrue();
        streamOutcome.Header.Should().Be(expected);
        stream.Position.Should().Be(NgramFormatConstants.HeaderSizeBytes);
    }

    [Fact]
    public void WriteToAndReadFrom_NullStreamOrShortSpan_ThrowExpectedExceptions()
    {
        var header = new NgramBinaryHeaderV2("uk-UA", 10, 20, 1u);

        ((Action)(() => header.WriteTo((Stream)null!)))
            .Should().ThrowExactly<ArgumentNullException>().WithParameterName("stream");

        ((Action)(() => NgramBinaryHeaderV2.ReadFrom((Stream)null!)))
            .Should().ThrowExactly<ArgumentNullException>().WithParameterName("stream");

        Action writeShort = () =>
        {
            Span<byte> shortDest = stackalloc byte[NgramFormatConstants.HeaderSizeBytes - 1];
            header.WriteTo(shortDest);
        };
        writeShort.Should().ThrowExactly<ArgumentException>().WithParameterName("destination");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(33)]
    public void ReadFrom_TruncatedSpanAndStream_ReturnTruncatedStatus(int byteCount)
    {
        byte[] valid = CreateValidHeaderBytes();

        HeaderParseOutcome<NgramBinaryHeaderV2> spanOutcome = NgramBinaryHeaderV2.ReadFrom(valid.AsSpan(0, byteCount));
        spanOutcome.IsSuccess.Should().BeFalse();
        spanOutcome.Status.Should().Be(HeaderParseStatus.Truncated);

        using var stream = new MemoryStream(valid[..byteCount]);
        HeaderParseOutcome<NgramBinaryHeaderV2> streamOutcome = NgramBinaryHeaderV2.ReadFrom(stream);
        streamOutcome.IsSuccess.Should().BeFalse();
        streamOutcome.Status.Should().Be(HeaderParseStatus.Truncated);
    }

    [Fact]
    public void ReadFrom_InvalidMagic_ReturnsInvalidMagicWithFoundMagic()
    {
        byte[] bytes = CreateValidHeaderBytes();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0, 4), 0x5045524Fu);

        HeaderParseOutcome<NgramBinaryHeaderV2> outcome = NgramBinaryHeaderV2.ReadFrom(bytes);
        outcome.IsSuccess.Should().BeFalse();
        outcome.Status.Should().Be(HeaderParseStatus.InvalidMagic);
        outcome.FoundMagic.Should().Be(0x5045524Fu);
    }

    [Theory]
    [InlineData((ushort)0)]
    [InlineData((ushort)1)]
    [InlineData((ushort)3)]
    [InlineData(ushort.MaxValue)]
    public void ReadFrom_UnsupportedVersion_ReturnsUnsupportedVersionWithFoundVersion(ushort badVersion)
    {
        byte[] bytes = CreateValidHeaderBytes();
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4, 2), badVersion);

        HeaderParseOutcome<NgramBinaryHeaderV2> outcome = NgramBinaryHeaderV2.ReadFrom(bytes);
        outcome.IsSuccess.Should().BeFalse();
        outcome.Status.Should().Be(HeaderParseStatus.UnsupportedVersion);
        outcome.FoundMagic.Should().Be(NgramFormatConstants.MagicNumber);
        outcome.FoundVersion.Should().Be(badVersion);
    }

    [Theory]
    [InlineData(0x00)]
    [InlineData(0x20)]
    [InlineData(0x80)]
    public void ReadFrom_InvalidLanguageTag_ReturnsInvalidMetadata(byte tagByte)
    {
        byte[] bytes = CreateValidHeaderBytes();
        bytes.AsSpan(6, NgramFormatConstants.LanguageTagFieldBytes).Fill(tagByte);

        HeaderParseOutcome<NgramBinaryHeaderV2> outcome = NgramBinaryHeaderV2.ReadFrom(bytes);
        outcome.IsSuccess.Should().BeFalse();
        outcome.Status.Should().Be(HeaderParseStatus.InvalidMetadata);
    }

    [Theory]
    [InlineData(22)]
    [InlineData(26)]
    public void ReadFrom_NegativeCounts_ReturnInvalidMetadata(int offset)
    {
        byte[] bytes = CreateValidHeaderBytes();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset, 4), -1);

        HeaderParseOutcome<NgramBinaryHeaderV2> outcome = NgramBinaryHeaderV2.ReadFrom(bytes);
        outcome.IsSuccess.Should().BeFalse();
        outcome.Status.Should().Be(HeaderParseStatus.InvalidMetadata);
        outcome.DiagnosticMessage.Should().Contain("negative");
    }

    private static byte[] CreateValidHeaderBytes()
    {
        var header = new NgramBinaryHeaderV2("uk-UA", 100, 200, 0xCAFEBABEu);
        byte[] bytes = new byte[NgramFormatConstants.HeaderSizeBytes];
        header.WriteTo(bytes);
        return bytes;
    }
}
