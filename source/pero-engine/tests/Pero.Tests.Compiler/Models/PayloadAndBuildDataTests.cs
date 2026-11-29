using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Models;

public sealed class PayloadAndBuildDataTests
{
    [Fact]
    public void ForwardPayload_ImplementsValueEqualityAcrossFrequencyAndRuleIds()
    {
        var a = new ForwardPayload(20, [1, 4, 9]);
        var same = new ForwardPayload(20, [1, 4, 9]);
        var diffFreq = new ForwardPayload(21, [1, 4, 9]);
        var diffRules = new ForwardPayload(20, [1, 5, 9]);
        var diffLength = new ForwardPayload(20, [1, 4]);

        a.Equals(a).Should().BeTrue();
        a.Equals(same).Should().BeTrue();
        a.Equals((object)same).Should().BeTrue();
        a.GetHashCode().Should().Be(same.GetHashCode());

        a.Equals(diffFreq).Should().BeFalse();
        a.Equals(diffRules).Should().BeFalse();
        a.Equals(diffLength).Should().BeFalse();

        new ForwardPayload(20, [1]).Equals((ForwardPayload?)null).Should().BeFalse();
        new ForwardPayload(20, [1]).Equals((object)"other").Should().BeFalse();

        ((Action)(() => _ = new ForwardPayload(10, null!))).Should().ThrowExactly<ArgumentNullException>();
    }

    [Fact]
    public void LemmaPayload_AndMorphologyRule_ImplementValueEquality()
    {
        var l1 = new LemmaPayload(17);
        var l2 = new LemmaPayload(17);
        var l3 = new LemmaPayload(18);

        l1.Equals(l1).Should().BeTrue();
        l1.Equals(l2).Should().BeTrue();
        l1.Equals((object)l2).Should().BeTrue();
        l1.GetHashCode().Should().Be(l2.GetHashCode());
        l1.Equals(l3).Should().BeFalse();

        new LemmaPayload(17).Equals((LemmaPayload?)null).Should().BeFalse();
        new LemmaPayload(17).Equals((object)"other").Should().BeFalse();

        var r1 = new MorphologyRule(2, "ати", 5);
        var r2 = new MorphologyRule(2, "ати", 5);
        r1.Should().Be(r2);
    }

    [Fact]
    public void FstSuffixDictionaryBuildData_ReleaseMethodsFreeMemorySafely()
    {
        var data = new FstSuffixDictionaryBuildData();
        data.FormMap["a"] = data.ForwardRuleStore.Prepend(CompactRuleStore.NullIndex, 1);
        data.LemmaMap["a"] = data.ReverseRuleStore.Prepend(CompactRuleStore.NullIndex, 2);
        data.LemmaEntries.Add(("a", new LemmaPayload(0)));
        data.ForwardRoot = new FstNode<ForwardPayload>();
        data.LemmaRoot = new FstNode<LemmaPayload>();

        data.ReleaseLemmaParsingState();
        data.LemmaMap.Should().BeEmpty();
        data.ReverseRuleStore.Count.Should().Be(0);

        data.ReleaseForwardParsingState();
        data.FormMap.Should().BeEmpty();
        data.ForwardRuleStore.Count.Should().Be(0);

        data.ReleaseForwardTree();
        data.ForwardRoot.Should().BeNull();

        data.ReleaseLemmaTree();
        data.LemmaEntries.Should().BeEmpty();
        data.LemmaRoot.Should().BeNull();
    }
}
