using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Fst;

public sealed class FstNodeAndDawgBuilderTests
{
    [Fact]
    public void FstNode_ArcMutationFreezingAndEquality_WorkAsContracted()
    {
        var leafA = new FstNode<LemmaPayload> { IsFinal = true, Payload = new LemmaPayload(1) };
        var leafB = new FstNode<LemmaPayload> { IsFinal = true, Payload = new LemmaPayload(1) };
        leafA.FreezeArcs();
        leafB.FreezeArcs();

        leafA.IsFrozen.Should().BeTrue();
        leafA.ArcCount.Should().Be(0);
        leafA.GetArcsSpan().Length.Should().Be(0);
        leafA.Equals(leafB).Should().BeTrue();
        leafA.Equals((object)leafB).Should().BeTrue();
        leafA.GetHashCode().Should().Be(leafB.GetHashCode());

        new FstNode<LemmaPayload>().Equals((FstNode<LemmaPayload>?)null).Should().BeFalse();
        new FstNode<LemmaPayload>().Equals((object)"other").Should().BeFalse();

        var node1 = new FstNode<LemmaPayload>();
        var node2 = new FstNode<LemmaPayload>();

        // Out-of-order insertion + duplicate key replacement
        node1.SetOrAppendArc('я', leafB);
        node1.SetOrAppendArc('а', leafB);
        node1.SetOrAppendArc('я', leafA);
        node1.SetOrAppendArc('м', leafA);
        node1.ReplaceLastArcTarget('а', leafA);

        node2.SetOrAppendArc('а', leafA);
        node2.SetOrAppendArc('м', leafA);
        node2.SetOrAppendArc('я', leafA);

        node1.FreezeArcs();
        node2.FreezeArcs();
        node1.FreezeArcs(); // Idempotent

        node1.ArcCount.Should().Be(3);
        ReadOnlySpan<FstArc<LemmaPayload>> span = node1.GetArcsSpan();
        span[0].Key.Should().Be('а');
        span[1].Key.Should().Be('м');
        span[2].Key.Should().Be('я');

        node1.Equals(node2).Should().BeTrue();
        node1.GetHashCode().Should().Be(node2.GetHashCode());

        ((Action)(() => node1.SetOrAppendArc('б', leafA))).Should().ThrowExactly<InvalidOperationException>();
        ((Action)(() => node1.ReplaceLastArcTarget('а', leafA))).Should().ThrowExactly<InvalidOperationException>();

        var emptyMutable = new FstNode<LemmaPayload>();
        ((Action)(() => emptyMutable.ReplaceLastArcTarget('x', leafA))).Should().ThrowExactly<InvalidOperationException>();
        emptyMutable.SetOrAppendArc('a', leafA);
        ((Action)(() => emptyMutable.ReplaceLastArcTarget('z', leafA))).Should().ThrowExactly<KeyNotFoundException>();
    }

    [Fact]
    public void DawgBuilder_MinimizesSharedSuffixesAndMergesDuplicates()
    {
        var builder = new DawgBuilder<ForwardPayload>(
            static (a, b) => new ForwardPayload(
                Math.Max(a.Frequency, b.Frequency),
                [.. a.RuleIds, .. b.RuleIds]),
            expectedMinimizedCapacity: 16);

        // Strictly ascending ordinal order sharing suffix "ати"
        builder.Insert("бігати", new ForwardPayload(10, [1]));
        builder.Insert("бігати", new ForwardPayload(25, [2]));
        builder.Insert("казати", new ForwardPayload(12, [3]));
        builder.Insert("читати", new ForwardPayload(18, [4]));

        FstNode<ForwardPayload> root = builder.Finish();
        root.IsFrozen.Should().BeTrue();

        FstNode<ForwardPayload>? suffixFromB = FindSubtree(root, "біг");
        FstNode<ForwardPayload>? suffixFromK = FindSubtree(root, "каз");
        FstNode<ForwardPayload>? suffixFromCh = FindSubtree(root, "чит");

        suffixFromB.Should().NotBeNull();
        suffixFromK.Should().NotBeNull();
        suffixFromCh.Should().NotBeNull();

        var matchingBuilder = new DawgBuilder<LemmaPayload>(static (a, _) => a);
        matchingBuilder.Insert("бігати", new LemmaPayload(7));
        matchingBuilder.Insert("казати", new LemmaPayload(7));
        matchingBuilder.Insert("читати", new LemmaPayload(7));
        FstNode<LemmaPayload> minimizedRoot = matchingBuilder.Finish();

        FstNode<LemmaPayload>? sharedAti1 = FindSubtree(minimizedRoot, "біг");
        FstNode<LemmaPayload>? sharedAti2 = FindSubtree(minimizedRoot, "каз");
        FstNode<LemmaPayload>? sharedAti3 = FindSubtree(minimizedRoot, "чит");

        ReferenceEquals(sharedAti1, sharedAti2).Should().BeTrue("identical suffix subtrees must share the same minimized FstNode");
        ReferenceEquals(sharedAti2, sharedAti3).Should().BeTrue();

        // Duplicate merge verification on forward root
        FstNode<ForwardPayload>? bigaty = FindSubtree(root, "бігати");
        bigaty.Should().NotBeNull();
        bigaty!.IsFinal.Should().BeTrue();
        bigaty.Payload!.Frequency.Should().Be(25);
        bigaty.Payload.RuleIds.Should().Equal((ushort)1, (ushort)2);
    }

    [Fact]
    public void DawgBuilder_UnsortedOrInvalidInsertions_ThrowExpectedExceptions()
    {
        var builder = new DawgBuilder<LemmaPayload>(static (a, _) => a);
        builder.Insert("бета", new LemmaPayload(1));

        ((Action)(() => builder.Insert("альфа", new LemmaPayload(2)))).Should().ThrowExactly<InvalidOperationException>();
        ((Action)(() => builder.Insert("", new LemmaPayload(1)))).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => builder.Insert("гамма", null!))).Should().ThrowExactly<ArgumentNullException>();
    }

    private static FstNode<TPayload>? FindSubtree<TPayload>(FstNode<TPayload> root, string prefix)
        where TPayload : IEquatable<TPayload>
    {
        FstNode<TPayload> current = root;
        foreach (char c in prefix)
        {
            FstNode<TPayload>? next = null;
            foreach (FstArc<TPayload> arc in current.GetArcsSpan())
            {
                if (arc.Key == c)
                {
                    next = arc.Target;
                    break;
                }
            }

            if (next is null)
                return null;

            current = next;
        }

        return current;
    }
}
