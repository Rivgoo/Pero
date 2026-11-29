using Pero.Core.Text;

namespace Pero.Tests.Core.Text;

public sealed class OffsetAnchorTests
{
    [Fact]
    public void OffsetAnchor_ComputesEndCoordinatesAndCumulativeDelta()
    {
        var deletion = new OffsetAnchor(normalizedStart: 5, rawStart: 6, normalizedLength: 0, rawLength: 2);
        deletion.NormalizedEnd.Should().Be(5);
        deletion.RawEnd.Should().Be(8);
        deletion.CumulativeDelta.Should().Be(3);

        var expansion = new OffsetAnchor(normalizedStart: 2, rawStart: 2, normalizedLength: 3, rawLength: 1);
        expansion.NormalizedEnd.Should().Be(5);
        expansion.RawEnd.Should().Be(3);
        expansion.CumulativeDelta.Should().Be(-2);
    }

    [Theory]
    [InlineData(-1, 0, 0, 0)]
    [InlineData(0, -1, 0, 0)]
    [InlineData(0, 0, -1, 0)]
    [InlineData(0, 0, 0, -1)]
    public void OffsetAnchor_RejectsNegativeCoordinates(int normStart, int rawStart, int normLen, int rawLen)
    {
        Action act = () => _ = new OffsetAnchor(normStart, rawStart, normLen, rawLen);
        act.Should().ThrowExactly<ArgumentOutOfRangeException>();
    }
}
