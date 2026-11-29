using System.Collections;

namespace Pero.Core.Document;

/// <summary>
/// Zero-copy read-only window over a contiguous segment of a backing <see cref="IReadOnlyList{T}"/>.
/// </summary>
internal sealed class ReadOnlyListSlice<T> : IReadOnlyList<T>
{
    private readonly IReadOnlyList<T> _source;
    private readonly int _offset;

    public ReadOnlyListSlice(IReadOnlyList<T> source, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (offset + count > source.Count)
            throw new ArgumentOutOfRangeException(nameof(count), "Slice exceeds source collection bounds.");

        _source = source;
        _offset = offset;
        Count = count;
    }

    public int Count { get; }

    public T this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count)
                throw new ArgumentOutOfRangeException(nameof(index));

            return _source[_offset + index];
        }
    }

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
            yield return _source[_offset + i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
