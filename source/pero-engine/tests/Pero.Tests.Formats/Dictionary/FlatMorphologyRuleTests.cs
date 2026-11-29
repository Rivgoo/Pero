using Pero.Formats.Dictionary;

namespace Pero.Tests.Formats.Dictionary;

public sealed class FlatMorphologyRuleTests
{
    private static readonly byte[] _expectedWireBytes = [0xAB, 0x78, 0x56, 0x34, 0x12, 0xCD, 0x7F, 0x9E];

    public static TheoryData<byte, uint, byte, ushort> RuleCases => new()
    {
        { 0, 0u, 0, 0 },
        { 3, 1024u, 5, 42 },
        { 255, uint.MaxValue, 255, ushort.MaxValue }
    };

    [Fact]
    public void SerializedSizeBytes_EqualsEight() =>
        FlatMorphologyRule.SerializedSizeBytes.Should().Be(8);

    [Fact]
    public void WriteToSpan_SerializesExactLittleEndianWireLayout()
    {
        var rule = new FlatMorphologyRule(0xAB, 0x12345678u, 0xCD, (ushort)0x9E7Fu);
        Span<byte> buffer = stackalloc byte[FlatMorphologyRule.SerializedSizeBytes];

        rule.WriteTo(buffer);

        buffer.ToArray().Should().Equal(_expectedWireBytes);
    }

    [Theory]
    [MemberData(nameof(RuleCases))]
    public void WriteToAndReadFrom_RoundTripAcrossSpanBinaryWriterAndStream(
        byte cutLength,
        uint suffixOffset,
        byte suffixLength,
        ushort tagId)
    {
        var original = new FlatMorphologyRule(cutLength, suffixOffset, suffixLength, tagId);

        Span<byte> spanBuffer = stackalloc byte[FlatMorphologyRule.SerializedSizeBytes];
        original.WriteTo(spanBuffer);
        FlatMorphologyRule fromSpan = FlatMorphologyRule.ReadFrom(spanBuffer);
        fromSpan.Should().Be(original);

        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            original.WriteTo(writer);

        stream.Position.Should().Be(FlatMorphologyRule.SerializedSizeBytes);
        stream.Position = 0;

        FlatMorphologyRule fromStream = FlatMorphologyRule.ReadFrom(stream);
        fromStream.Should().Be(original);
        stream.Position.Should().Be(FlatMorphologyRule.SerializedSizeBytes);
    }

    [Fact]
    public void WriteToAndReadFrom_NullOrUndersizedInputs_ThrowExpectedExceptions()
    {
        var rule = new FlatMorphologyRule(1, 2, 3, 4);

        ((Action)(() => rule.WriteTo((BinaryWriter)null!)))
            .Should().ThrowExactly<ArgumentNullException>().WithParameterName("writer");

        ((Action)(() => FlatMorphologyRule.ReadFrom((Stream)null!)))
            .Should().ThrowExactly<ArgumentNullException>().WithParameterName("stream");

        Action writeShort = () =>
        {
            Span<byte> shortDest = stackalloc byte[7];
            rule.WriteTo(shortDest);
        };
        writeShort.Should().ThrowExactly<ArgumentException>().WithParameterName("destination");

        Action readShort = () =>
        {
            ReadOnlySpan<byte> shortSource = stackalloc byte[7];
            FlatMorphologyRule.ReadFrom(shortSource);
        };
        readShort.Should().ThrowExactly<ArgumentException>().WithParameterName("source");

        using var truncatedStream = new MemoryStream([1, 2, 3, 4, 5, 6, 7]);
        ((Action)(() => FlatMorphologyRule.ReadFrom(truncatedStream)))
            .Should().ThrowExactly<EndOfStreamException>();
    }
}
