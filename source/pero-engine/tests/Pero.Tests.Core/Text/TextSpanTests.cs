using Pero.Core.Text;

namespace Pero.Tests.Core.Text;

public sealed class TextSpanTests
{
    [Fact]
    public void Constructor_AndFromBounds_EnforceNonNegativeAndOrderedBounds()
    {
        var span = new TextSpan(3, 5);
        span.Start.Should().Be(3);
        span.Length.Should().Be(5);
        span.End.Should().Be(8);
        span.IsEmpty.Should().BeFalse();
        span.ToString().Should().Be("[3..8)");

        TextSpan.Empty.IsEmpty.Should().BeTrue();
        TextSpan.FromBounds(3, 8).Should().Be(span);

        ((Action)(() => _ = new TextSpan(-1, 2))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new TextSpan(0, -1))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = TextSpan.FromBounds(5, 4))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = TextSpan.FromBounds(-1, 4))).Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void OverlapsWith_AndIntersectsOrTouches_DistinguishTouchingAndEmptySpans()
    {
        var left = TextSpan.FromBounds(0, 5);
        var touchingRight = TextSpan.FromBounds(5, 10);
        var overlapping = TextSpan.FromBounds(4, 8);
        var disjoint = TextSpan.FromBounds(6, 10);
        var emptyInside = new TextSpan(3, 0);

        left.OverlapsWith(touchingRight).Should().BeFalse();
        left.IntersectsOrTouches(touchingRight).Should().BeTrue();

        left.OverlapsWith(overlapping).Should().BeTrue();
        left.IntersectsOrTouches(overlapping).Should().BeTrue();

        left.OverlapsWith(disjoint).Should().BeFalse();
        left.IntersectsOrTouches(disjoint).Should().BeFalse();

        left.OverlapsWith(emptyInside).Should().BeFalse();
        left.IntersectsOrTouches(emptyInside).Should().BeTrue();
    }

    [Fact]
    public void Contains_Intersect_AndUnion_ComputeExactIntervals()
    {
        var outer = TextSpan.FromBounds(2, 10);
        var inner = TextSpan.FromBounds(4, 8);
        var halfOutside = TextSpan.FromBounds(5, 12);
        var touching = TextSpan.FromBounds(10, 14);

        outer.Contains(inner).Should().BeTrue();
        outer.Contains(outer).Should().BeTrue();
        outer.Contains(halfOutside).Should().BeFalse();

        outer.Contains(2).Should().BeTrue();
        outer.Contains(9).Should().BeTrue();
        outer.Contains(10).Should().BeFalse();
        outer.Contains(1).Should().BeFalse();

        outer.Intersect(halfOutside).Should().Be(TextSpan.FromBounds(5, 10));
        outer.Intersect(touching).Should().BeNull();

        outer.Union(touching).Should().Be(TextSpan.FromBounds(2, 14));
    }
}
