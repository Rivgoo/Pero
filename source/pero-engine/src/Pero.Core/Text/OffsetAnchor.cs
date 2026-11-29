namespace Pero.Core.Text;

/// <summary>
/// Records a contiguous edit where normalization altered the UTF-16 character length
/// between raw input coordinates and normalized coordinates.
/// </summary>
public readonly record struct OffsetAnchor
{
    public OffsetAnchor(int normalizedStart, int rawStart, int normalizedLength, int rawLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(normalizedStart);
        ArgumentOutOfRangeException.ThrowIfNegative(rawStart);
        ArgumentOutOfRangeException.ThrowIfNegative(normalizedLength);
        ArgumentOutOfRangeException.ThrowIfNegative(rawLength);

        NormalizedStart = normalizedStart;
        RawStart = rawStart;
        NormalizedLength = normalizedLength;
        RawLength = rawLength;
    }

    public int NormalizedStart { get; }
    public int RawStart { get; }
    public int NormalizedLength { get; }
    public int RawLength { get; }

    public int NormalizedEnd => NormalizedStart + NormalizedLength;
    public int RawEnd => RawStart + RawLength;
    public int CumulativeDelta => RawEnd - NormalizedEnd;
}
