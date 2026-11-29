using Pero.Core.Text;

namespace Pero.Tests.Core.Text;

public sealed class SourceTextTests
{
    [Fact]
    public void Constructor_ThrowsOnNull_AndTracksEmptyState()
    {
        ((Action)(() => _ = new SourceText(null!))).Should().ThrowExactly<ArgumentNullException>();

        var empty = new SourceText(string.Empty);
        empty.IsEmpty.Should().BeTrue();
        empty.Length.Should().Be(0);
    }

    [Fact]
    public void SliceAndAsSpan_ReturnExactContentAndProtectBounds()
    {
        const string raw = "Привіт, світ!";
        var source = new SourceText(raw);

        source.IsEmpty.Should().BeFalse();
        source.Length.Should().Be(raw.Length);
        ReferenceEquals(source.Slice(new TextSpan(0, raw.Length)), raw).Should().BeTrue();
        source.Slice(TextSpan.Empty).Should().BeEmpty();
        source.Slice(new TextSpan(8, 4)).Should().Be("світ");

        source.AsSpan().ToString().Should().Be(raw);
        source.AsSpan(new TextSpan(0, 6)).ToString().Should().Be("Привіт");

        ((Action)(() => source.Slice(new TextSpan(raw.Length, 1)))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => source.AsSpan(new TextSpan(raw.Length, 1)))).Should().ThrowExactly<ArgumentOutOfRangeException>();
    }
}
