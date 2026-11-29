namespace Pero.Core.Text;

/// <summary>
/// Lossless piecewise-monotonic projection mapping normalized-text spans back to exact raw <see cref="SourceText"/> offsets.
/// Provides O(1) identity fast-path when normalization made zero length-changing edits and O(log K) projection otherwise.
/// </summary>
public sealed class SourceMap
{
    private readonly OffsetAnchor[] _anchors;

    private SourceMap(int rawLength, int normalizedLength, OffsetAnchor[] anchors)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rawLength);
        ArgumentOutOfRangeException.ThrowIfNegative(normalizedLength);

        RawLength = rawLength;
        NormalizedLength = normalizedLength;
        _anchors = anchors;
    }

    public int RawLength { get; }
    public int NormalizedLength { get; }
    public bool IsIdentity => _anchors.Length == 0 && RawLength == NormalizedLength;
    public IReadOnlyList<OffsetAnchor> Anchors => _anchors;

    public static SourceMap Identity(int length) => new(length, length, []);

    public static SourceMap FromAnchors(int rawLength, int normalizedLength, IReadOnlyList<OffsetAnchor> anchors)
    {
        ArgumentNullException.ThrowIfNull(anchors);

        if (anchors.Count == 0)
        {
            if (rawLength != normalizedLength)
                throw new ArgumentException("Anchor list cannot be empty when raw and normalized lengths differ.", nameof(anchors));

            return Identity(rawLength);
        }

        var copy = new OffsetAnchor[anchors.Count];
        for (int i = 0; i < anchors.Count; i++)
        {
            var current = anchors[i];
            if (current.NormalizedEnd > normalizedLength || current.RawEnd > rawLength)
                throw new ArgumentOutOfRangeException(nameof(anchors), "Anchor bounds exceed text lengths.");

            if (i > 0)
            {
                var prev = copy[i - 1];
                if (current.NormalizedStart < prev.NormalizedEnd || current.RawStart < prev.RawEnd)
                    throw new ArgumentException("Anchors must be monotonically non-overlapping.", nameof(anchors));
            }

            copy[i] = current;
        }

        return new SourceMap(rawLength, normalizedLength, copy);
    }

    public TextSpan MapToRaw(TextSpan normalizedSpan)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(normalizedSpan.End, NormalizedLength, nameof(normalizedSpan));

        if (_anchors.Length == 0)
            return normalizedSpan;

        if (normalizedSpan.IsEmpty)
        {
            int rawPosition = MapInsertionPoint(normalizedSpan.Start);
            return new TextSpan(rawPosition, 0);
        }

        int rawStart = MapStart(normalizedSpan.Start);
        int rawEnd = MapEnd(normalizedSpan.End);

        if (rawEnd < rawStart)
            rawEnd = rawStart;

        return TextSpan.FromBounds(rawStart, rawEnd);
    }

    private int MapStart(int normStart)
    {
        int index = FindLastAnchorWithNormalizedStartAtOrBefore(normStart);
        if (index < 0)
            return normStart;

        var anchor = _anchors[index];
        if (anchor.NormalizedLength > 0 && normStart < anchor.NormalizedEnd)
            return anchor.RawStart;

        return anchor.RawEnd + (normStart - anchor.NormalizedEnd);
    }

    private int MapEnd(int normEnd)
    {
        int index = FindLastAnchorWithNormalizedStartBefore(normEnd);
        if (index < 0)
            return normEnd;

        var anchor = _anchors[index];
        if (normEnd <= anchor.NormalizedEnd)
            return anchor.RawEnd;

        return anchor.RawEnd + (normEnd - anchor.NormalizedEnd);
    }

    private int MapInsertionPoint(int normPosition)
    {
        int index = FindLastAnchorWithNormalizedStartAtOrBefore(normPosition);
        if (index < 0)
            return normPosition;

        var anchor = _anchors[index];
        if (anchor.NormalizedLength > 0 && normPosition < anchor.NormalizedEnd)
            return anchor.RawStart;

        return anchor.RawEnd + (normPosition - anchor.NormalizedEnd);
    }

    private int FindLastAnchorWithNormalizedStartAtOrBefore(int normPos)
    {
        int lo = 0;
        int hi = _anchors.Length - 1;
        int result = -1;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_anchors[mid].NormalizedStart <= normPos)
            {
                result = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return result;
    }

    private int FindLastAnchorWithNormalizedStartBefore(int normPos)
    {
        int lo = 0;
        int hi = _anchors.Length - 1;
        int result = -1;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_anchors[mid].NormalizedStart < normPos)
            {
                result = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return result;
    }
}
