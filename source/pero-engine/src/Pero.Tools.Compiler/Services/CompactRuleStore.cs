using System.Runtime.InteropServices;
using Pero.Core.Common.Guards;

namespace Pero.Tools.Compiler.Services;

/// <summary>
/// Paged Small-Object-Heap struct arena storing singly linked <see cref="ushort"/> rule chains.
/// Eliminates millions of per-word <see cref="List{T}"/> heap wrappers and LOH resize spikes during dictionary parsing.
/// </summary>
public sealed class CompactRuleStore
{
    public const int NullIndex = -1;

    private const int PageShift = 13; // 8,192 entries per 64 KB SOH page
    private const int PageSize = 1 << PageShift;
    private const int PageMask = PageSize - 1;

    private readonly List<RuleLink[]> _pages = [];
    private int _count;

    public int Count => _count;

    public int Prepend(int currentHead, ushort ruleId)
    {
        int index = _count;
        if (index == int.MaxValue)
            throw new InvalidOperationException("CompactRuleStore exceeded maximum addressable slot capacity.");

        int pageIndex = index >> PageShift;
        if (pageIndex == _pages.Count)
            _pages.Add(new RuleLink[PageSize]);

        _pages[pageIndex][index & PageMask] = new RuleLink(ruleId, currentHead);
        _count = index + 1;
        return index;
    }

    public int CopyDistinctRules(int headIndex, List<ushort> scratchDestination)
    {
        Guard.NotNull(scratchDestination);

        scratchDestination.Clear();
        int current = headIndex;

        while (current != NullIndex)
        {
            RuleLink link = _pages[current >> PageShift][current & PageMask];
            scratchDestination.Add(link.RuleId);
            current = link.NextIndex;
        }

        if (scratchDestination.Count <= 1)
            return scratchDestination.Count;

        scratchDestination.Sort();

        Span<ushort> span = CollectionsMarshal.AsSpan(scratchDestination);
        int writeIndex = 1;
        ushort lastWritten = span[0];

        for (int i = 1; i < span.Length; i++)
        {
            ushort candidate = span[i];
            if (candidate == lastWritten)
                continue;

            span[writeIndex++] = candidate;
            lastWritten = candidate;
        }

        if (writeIndex < scratchDestination.Count)
            scratchDestination.RemoveRange(writeIndex, scratchDestination.Count - writeIndex);

        return writeIndex;
    }

    public void Clear()
    {
        _pages.Clear();
        _count = 0;
    }

    private readonly record struct RuleLink(ushort RuleId, int NextIndex);
}
