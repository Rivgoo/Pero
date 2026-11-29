using System.IO.Compression;

namespace Pero.Testing.Shared.Builders;

/// <summary>
/// Decompresses valid binary artifacts, applies targeted byte mutations or truncations,
/// and re-compresses them into fresh streams to deterministically test reader validation paths.
/// </summary>
public static class BinaryFaultInjector
{
    public static byte[] DecompressAll(byte[] compressedBytes)
    {
        ArgumentNullException.ThrowIfNull(compressedBytes);

        using var input = new MemoryStream(compressedBytes);
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        deflate.CopyTo(output);
        return output.ToArray();
    }

    public static MemoryStream MutateCompressedPayload(
        byte[] validCompressedBytes,
        Action<byte[]> mutateDecompressed)
    {
        ArgumentNullException.ThrowIfNull(validCompressedBytes);
        ArgumentNullException.ThrowIfNull(mutateDecompressed);

        byte[] decompressed = DecompressAll(validCompressedBytes);
        mutateDecompressed(decompressed);
        return CompressBytes(decompressed);
    }

    public static MemoryStream TruncateCompressedPayload(
        byte[] validCompressedBytes,
        int maxDecompressedBytes)
    {
        ArgumentNullException.ThrowIfNull(validCompressedBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDecompressedBytes);

        byte[] decompressed = DecompressAll(validCompressedBytes);
        int length = Math.Min(maxDecompressedBytes, decompressed.Length);
        return CompressBytes(decompressed.AsSpan(0, length));
    }

    public static MemoryStream CompressBytes(ReadOnlySpan<byte> rawBytes)
    {
        var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
            deflate.Write(rawBytes);

        output.Position = 0;
        return output;
    }
}
