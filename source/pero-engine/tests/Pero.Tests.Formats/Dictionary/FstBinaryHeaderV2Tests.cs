using System.Buffers.Binary;
using Pero.Formats.Dictionary;
using Pero.Formats.Headers;

namespace Pero.Tests.Formats.Dictionary;

public sealed class FstBinaryHeaderV2Tests
{
    [Theory]
    [InlineData(null, typeof(ArgumentNullException))]
    [InlineData("", typeof(ArgumentException))]
    [InlineData("   ", typeof(ArgumentException))]
    public void Constructor_RejectsNullOrWhitespaceLanguageCode(string? languageCode, Type expectedException)
    {
        Action act = () => _ = new FstBinaryHeaderV2(languageCode!, 1, 1, 0, 0, 0, 0, 0, 0, 0);
        act.Should().Throw<ArgumentException>()
            .Where(ex => ex.GetType() == expectedException && ex.ParamName == "languageCode");
    }

    [Fact]
    public void WriteTo_ProducesExact58ByteLittleEndianLayout_AndRoundTripsSpanAndStream()
    {
        var expected = new FstBinaryHeaderV2(
            languageCode: "uk-UA",
            entryCount: 354_321u,
            lemmaCount: 48_910u,
            tagsBlobSize: 12_400u,
            rulesCount: FstFormatConstants.MaxRulesCount,
            reverseRulesCount: FstFormatConstants.MaxReverseRulesCount,
            paradigmsCount: FstFormatConstants.MaxParadigmsCount,
            fstSize: 4_123_456u,
            lemmaFstSize: 1_987_654u,
            payloadCrc32: 0xAABBCCDDu);

        byte[] buffer = new byte[FstFormatConstants.HeaderSizeBytes + 12];
        expected.WriteTo(buffer);

        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(0, 4)).Should().Be(FstFormatConstants.MagicNumber);
        BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(4, 2)).Should().Be(FstFormatConstants.FormatVersion);
        buffer.AsSpan(6, 5).ToArray().Should().Equal("uk-UA"u8.ToArray());
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(22, 4)).Should().Be(354_321u);
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(26, 4)).Should().Be(48_910u);
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(30, 4)).Should().Be(12_400u);
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(34, 4)).Should().Be(65_535u);
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(38, 4)).Should().Be(65_535u);
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(42, 4)).Should().Be(65_535u);
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(46, 4)).Should().Be(4_123_456u);
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(50, 4)).Should().Be(1_987_654u);
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(54, 4)).Should().Be(0xAABBCCDDu);

        HeaderParseOutcome<FstBinaryHeaderV2> spanOutcome = FstBinaryHeaderV2.ReadFrom(buffer.AsSpan(0, FstFormatConstants.HeaderSizeBytes));
        spanOutcome.IsSuccess.Should().BeTrue();
        spanOutcome.Status.Should().Be(HeaderParseStatus.Success);
        spanOutcome.FoundMagic.Should().Be(FstFormatConstants.MagicNumber);
        spanOutcome.FoundVersion.Should().Be(FstFormatConstants.FormatVersion);
        spanOutcome.Header.Should().Be(expected);

        using var stream = new MemoryStream();
        expected.WriteTo(stream);
        stream.Write("TRAILING_12B"u8);
        stream.Position = 0;

        HeaderParseOutcome<FstBinaryHeaderV2> streamOutcome = FstBinaryHeaderV2.ReadFrom(stream);
        streamOutcome.IsSuccess.Should().BeTrue();
        streamOutcome.Header.Should().Be(expected);
        stream.Position.Should().Be(FstFormatConstants.HeaderSizeBytes);
    }

    [Fact]
    public void WriteToAndReadFrom_NullStreamOrShortSpan_ThrowExpectedExceptions()
    {
        var header = new FstBinaryHeaderV2("uk-UA", 1, 1, 0, 0, 0, 0, 0, 0, 0);

        ((Action)(() => header.WriteTo((Stream)null!)))
            .Should().ThrowExactly<ArgumentNullException>().WithParameterName("stream");

        ((Action)(() => FstBinaryHeaderV2.ReadFrom((Stream)null!)))
            .Should().ThrowExactly<ArgumentNullException>().WithParameterName("stream");

        Action writeShort = () =>
        {
            Span<byte> shortDest = stackalloc byte[FstFormatConstants.HeaderSizeBytes - 1];
            header.WriteTo(shortDest);
        };
        writeShort.Should().ThrowExactly<ArgumentException>().WithParameterName("destination");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(57)]
    public void ReadFrom_TruncatedSpanAndStream_ReturnTruncatedStatus(int byteCount)
    {
        byte[] valid = CreateValidHeaderBytes();
        ReadOnlySpan<byte> truncatedSpan = valid.AsSpan(0, byteCount);

        HeaderParseOutcome<FstBinaryHeaderV2> spanOutcome = FstBinaryHeaderV2.ReadFrom(truncatedSpan);
        spanOutcome.IsSuccess.Should().BeFalse();
        spanOutcome.Status.Should().Be(HeaderParseStatus.Truncated);
        spanOutcome.DiagnosticMessage.Should().NotBeNullOrWhiteSpace();

        using var stream = new MemoryStream(valid[..byteCount]);
        HeaderParseOutcome<FstBinaryHeaderV2> streamOutcome = FstBinaryHeaderV2.ReadFrom(stream);
        streamOutcome.IsSuccess.Should().BeFalse();
        streamOutcome.Status.Should().Be(HeaderParseStatus.Truncated);
    }

    [Fact]
    public void ReadFrom_InvalidMagic_ReturnsInvalidMagicWithFoundMagic()
    {
        byte[] bytes = CreateValidHeaderBytes();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0, 4), 0x4E47524Du);

        HeaderParseOutcome<FstBinaryHeaderV2> spanOutcome = FstBinaryHeaderV2.ReadFrom(bytes);
        spanOutcome.IsSuccess.Should().BeFalse();
        spanOutcome.Status.Should().Be(HeaderParseStatus.InvalidMagic);
        spanOutcome.FoundMagic.Should().Be(0x4E47524Du);

        using var stream = new MemoryStream(bytes);
        HeaderParseOutcome<FstBinaryHeaderV2> streamOutcome = FstBinaryHeaderV2.ReadFrom(stream);
        streamOutcome.Status.Should().Be(HeaderParseStatus.InvalidMagic);
        streamOutcome.FoundMagic.Should().Be(0x4E47524Du);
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

        HeaderParseOutcome<FstBinaryHeaderV2> outcome = FstBinaryHeaderV2.ReadFrom(bytes);
        outcome.IsSuccess.Should().BeFalse();
        outcome.Status.Should().Be(HeaderParseStatus.UnsupportedVersion);
        outcome.FoundMagic.Should().Be(FstFormatConstants.MagicNumber);
        outcome.FoundVersion.Should().Be(badVersion);
    }

    [Theory]
    [InlineData(0x00)]
    [InlineData(0x20)]
    [InlineData(0xFF)]
    public void ReadFrom_InvalidLanguageTag_ReturnsInvalidMetadata(byte tagByte)
    {
        byte[] bytes = CreateValidHeaderBytes();
        bytes.AsSpan(6, FstFormatConstants.LanguageTagFieldBytes).Fill(tagByte);

        HeaderParseOutcome<FstBinaryHeaderV2> outcome = FstBinaryHeaderV2.ReadFrom(bytes);
        outcome.IsSuccess.Should().BeFalse();
        outcome.Status.Should().Be(HeaderParseStatus.InvalidMetadata);
        outcome.FoundMagic.Should().Be(FstFormatConstants.MagicNumber);
        outcome.FoundVersion.Should().Be(FstFormatConstants.FormatVersion);
    }

    [Theory]
    [InlineData(34)]
    [InlineData(38)]
    [InlineData(42)]
    public void ReadFrom_ExceedingRuleOrParadigmLimits_ReturnsInvalidMetadata(int offset)
    {
        byte[] bytes = CreateValidHeaderBytes();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), 65_536u);

        HeaderParseOutcome<FstBinaryHeaderV2> outcome = FstBinaryHeaderV2.ReadFrom(bytes);
        outcome.IsSuccess.Should().BeFalse();
        outcome.Status.Should().Be(HeaderParseStatus.InvalidMetadata);
        outcome.DiagnosticMessage.Should().Contain("exceed format limits");
    }

    private static byte[] CreateValidHeaderBytes()
    {
        var header = new FstBinaryHeaderV2("uk-UA", 10, 5, 20, 1, 1, 1, 64, 32, 0x12345678u);
        byte[] bytes = new byte[FstFormatConstants.HeaderSizeBytes];
        header.WriteTo(bytes);
        return bytes;
    }
}
