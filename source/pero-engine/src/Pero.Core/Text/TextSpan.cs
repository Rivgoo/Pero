namespace Pero.Core.Text;

/// <summary>
/// Immutable half-open UTF-16 character span [Start, End).
/// </summary>
public readonly record struct TextSpan
{
    public TextSpan(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        Start = start;
        Length = length;
    }

    public static TextSpan Empty => default;

    public int Start { get; }
    public int Length { get; }
    public int End => Start + Length;
    public bool IsEmpty => Length == 0;

    public static TextSpan FromBounds(int start, int end)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfLessThan(end, start);

        return new TextSpan(start, end - start);
    }

    public bool OverlapsWith(TextSpan other) => Math.Max(Start, other.Start) < Math.Min(End, other.End);

    public bool IntersectsOrTouches(TextSpan other) => Math.Max(Start, other.Start) <= Math.Min(End, other.End);

    public bool Contains(TextSpan other) => Start <= other.Start && End >= other.End;

    public bool Contains(int position) => position >= Start && position < End;

    public TextSpan? Intersect(TextSpan other)
    {
        int start = Math.Max(Start, other.Start);
        int end = Math.Min(End, other.End);

        return start < end ? FromBounds(start, end) : null;
    }

    public TextSpan Union(TextSpan other) => FromBounds(Math.Min(Start, other.Start), Math.Max(End, other.End));

    public override string ToString() => $"[{Start}..{End})";
}
