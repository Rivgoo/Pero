using System.Buffers.Binary;

namespace Pero.Formats.Dictionary;

/// <summary>
/// Compact 8-byte serialized transformation rule referencing the shared suffix pool.
/// </summary>
public readonly record struct FlatMorphologyRule(
    byte CutLength,
    uint SuffixOffset,
    byte SuffixLength,
    ushort TagId)
{
    public const int SerializedSizeBytes = 8;

    public void WriteTo(Span<byte> destination)
    {
        if (destination.Length < SerializedSizeBytes)
            throw new ArgumentException($"Destination buffer must be at least {SerializedSizeBytes} bytes.", nameof(destination));

        destination[0] = CutLength;
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(1, 4), SuffixOffset);
        destination[5] = SuffixLength;
        BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(6, 2), TagId);
    }

    public void WriteTo(BinaryWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        Span<byte> buffer = stackalloc byte[SerializedSizeBytes];
        WriteTo(buffer);
        writer.Write(buffer);
    }

    public static FlatMorphologyRule ReadFrom(ReadOnlySpan<byte> source)
    {
        if (source.Length < SerializedSizeBytes)
            throw new ArgumentException($"Source buffer must be at least {SerializedSizeBytes} bytes.", nameof(source));

        byte cutLength = source[0];
        uint suffixOffset = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(1, 4));
        byte suffixLength = source[5];
        ushort tagId = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(6, 2));

        return new FlatMorphologyRule(cutLength, suffixOffset, suffixLength, tagId);
    }

    public static FlatMorphologyRule ReadFrom(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Span<byte> buffer = stackalloc byte[SerializedSizeBytes];
        stream.ReadExactly(buffer);
        return ReadFrom(buffer);
    }
}
