using Pero.Formats.Encoding;

namespace Pero.Tests.Formats.Encoding;

public sealed class FixedAsciiTagCodecTests
{
    [Theory]
    [InlineData("uk")]
    [InlineData("uk-UA")]
    [InlineData("en-US")]
    [InlineData("sr-Latn-RS")]
    [InlineData("1234567890123456")]
    public void Write_ThenTryRead_RoundTripsValidTagsAndZeroesRemainder(string tag)
    {
        Span<byte> buffer = stackalloc byte[16];
        buffer.Fill(0xFF);

        FixedAsciiTagCodec.Write(buffer, tag);

        for (int i = tag.Length; i < buffer.Length; i++)
            buffer[i].Should().Be(0, $"trailing byte {i} must be null-padded");

        bool readOk = FixedAsciiTagCodec.TryRead(buffer, out string parsed);
        readOk.Should().BeTrue();
        parsed.Should().Be(tag);
    }

    [Theory]
    [InlineData(null, typeof(ArgumentNullException))]
    [InlineData("", typeof(ArgumentException))]
    [InlineData("   ", typeof(ArgumentException))]
    [InlineData("12345678901234567", typeof(ArgumentException))]
    [InlineData("українськ", typeof(ArgumentException))]
    public void Write_NullWhitespaceOrOversizedTag_ThrowsExpectedException(string? invalidTag, Type expectedException)
    {
        Action act = () =>
        {
            Span<byte> buffer = stackalloc byte[16];
            FixedAsciiTagCodec.Write(buffer, invalidTag!);
        };

        act.Should().Throw<ArgumentException>()
            .Where(ex => ex.GetType() == expectedException && ex.ParamName == "value");
    }

    [Fact]
    public void Write_WhenDestinationSmallerThanTagByteLength_ThrowsArgumentException()
    {
        Action act = () =>
        {
            Span<byte> shortDest = stackalloc byte[4];
            FixedAsciiTagCodec.Write(shortDest, "uk-UA");
        };

        act.Should().ThrowExactly<ArgumentException>().WithParameterName("value");
    }

    [Fact]
    public void TryRead_EmptyOrAllZeroOrWhitespace_ReturnsFalse()
    {
        FixedAsciiTagCodec.TryRead([], out string emptyVal).Should().BeFalse();
        emptyVal.Should().BeEmpty();

        Span<byte> zeros = stackalloc byte[16];
        FixedAsciiTagCodec.TryRead(zeros, out string zeroVal).Should().BeFalse();
        zeroVal.Should().BeEmpty();

        FixedAsciiTagCodec.TryRead("   \0\0\0"u8, out string wsVal).Should().BeFalse();
        wsVal.Should().BeEmpty();

        FixedAsciiTagCodec.TryRead("\0uk-UA"u8, out string leadingNullVal).Should().BeFalse();
        leadingNullVal.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0x01)]
    [InlineData(0x09)]
    [InlineData(0x1F)]
    [InlineData(0x7F)]
    [InlineData(0x80)]
    [InlineData(0xFF)]
    public void TryRead_ControlOrNonAsciiBytes_ReturnsFalse(byte badByte)
    {
        Span<byte> source = [(byte)'u', (byte)'k', badByte, (byte)'U', (byte)'A'];

        bool ok = FixedAsciiTagCodec.TryRead(source, out string parsed);
        ok.Should().BeFalse();
        parsed.Should().BeEmpty();
    }

    [Fact]
    public void TryRead_RejectsNonAsciiWrittenByUtf8Write_AndIgnoresGarbageAfterNullTerminator()
    {
        Span<byte> nonAsciiBuffer = stackalloc byte[16];
        FixedAsciiTagCodec.Write(nonAsciiBuffer, "ук");
        FixedAsciiTagCodec.TryRead(nonAsciiBuffer, out string nonAsciiOut).Should().BeFalse();
        nonAsciiOut.Should().BeEmpty();

        Span<byte> terminated = [(byte)'u', (byte)'k', (byte)'-', (byte)'U', (byte)'A', 0x00, 0xFF, 0x01];
        FixedAsciiTagCodec.TryRead(terminated, out string valid).Should().BeTrue();
        valid.Should().Be("uk-UA");
    }
}
