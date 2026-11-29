using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Fst;

public sealed class CompactRuleStoreTests
{
    [Fact]
    public void CopyDistinctRules_WhenHeadIsNullIndex_ClearsScratchAndReturnsZero()
    {
        var store = new CompactRuleStore();
        var scratch = new List<ushort> { 99, 100 };

        int count = store.CopyDistinctRules(CompactRuleStore.NullIndex, scratch);

        count.Should().Be(0);
        scratch.Should().BeEmpty();
        store.Count.Should().Be(0);
    }

    [Fact]
    public void PrependAndCopyDistinctRules_DeduplicatesAndSortsAscending()
    {
        var store = new CompactRuleStore();
        int head = CompactRuleStore.NullIndex;

        head = store.Prepend(head, 5);
        head = store.Prepend(head, 2);
        head = store.Prepend(head, 5);
        head = store.Prepend(head, 1);
        head = store.Prepend(head, 2);

        var scratch = new List<ushort> { 999 };
        int distinctCount = store.CopyDistinctRules(head, scratch);

        store.Count.Should().Be(5);
        distinctCount.Should().Be(3);
        scratch.Should().Equal((ushort)1, (ushort)2, (ushort)5);
    }

    [Fact]
    public void Prepend_AcrossMultiple8192Pages_PreservesFullChainIntegrity()
    {
        const int totalEntries = 17_000; // Crosses 3 pages (8,192 slots per page)
        var store = new CompactRuleStore();
        int head = CompactRuleStore.NullIndex;

        for (int i = 0; i < totalEntries; i++)
            head = store.Prepend(head, (ushort)(totalEntries - 1 - i));

        store.Count.Should().Be(totalEntries);

        var scratch = new List<ushort>(totalEntries);
        int count = store.CopyDistinctRules(head, scratch);

        count.Should().Be(totalEntries);
        scratch[0].Should().Be(0);
        scratch[^1].Should().Be((ushort)(totalEntries - 1));
    }

    [Fact]
    public void ClearAndNullGuards_BehaveAsContracted()
    {
        var store = new CompactRuleStore();
        int head = store.Prepend(CompactRuleStore.NullIndex, 7);
        store.Count.Should().Be(1);

        store.Clear();
        store.Count.Should().Be(0);

        int nextHead = store.Prepend(CompactRuleStore.NullIndex, 3);
        var scratch = new List<ushort>();
        store.CopyDistinctRules(nextHead, scratch).Should().Be(1);
        scratch.Should().Equal((ushort)3);

        ((Action)(() => store.CopyDistinctRules(nextHead, null!))).Should().ThrowExactly<ArgumentNullException>();
    }
}
