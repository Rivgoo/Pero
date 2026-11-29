using Pero.Core.Identity;

namespace Pero.Tests.Core.Identity;

public sealed class RuleIdTests
{
    [Fact]
    public void Constructor_ValidatesAndPreservesValueEquality()
    {
        var a = new RuleId("UK_UA_PUNCT_SPACE_BEFORE");
        var b = new RuleId("UK_UA_PUNCT_SPACE_BEFORE");
        var c = new RuleId("UK_UA_SPELLING_ERROR");

        a.Value.Should().Be("UK_UA_PUNCT_SPACE_BEFORE");
        a.ToString().Should().Be("UK_UA_PUNCT_SPACE_BEFORE");
        a.Should().Be(b);
        a.Should().NotBe(c);

        ((Action)(() => _ = new RuleId(null!))).Should().ThrowExactly<ArgumentNullException>();
        ((Action)(() => _ = new RuleId("   "))).Should().ThrowExactly<ArgumentException>();
    }
}
