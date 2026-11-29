using System.Buffers;
using System.Buffers.Binary;
using Pero.Formats.Checksums;

namespace Pero.Engine.Data;

/// <summary>
/// Buffered binary payload reader accumulating IEEE CRC-32 strictly over consumed bytes
/// without requiring full uncompressed payload duplication in memory.
/// </summary>
internal sealed class Crc32PayloadReader
{
    private const int ChunkSizeBytes = 65_536;

    private readonly Stream _stream;
    private readonly byte[] _scratch = new byte[8];
    private uint _crc = Crc32.Initialize();

    public Crc32PayloadReader(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        _stream = stream;
    }

    public byte ReadByte()
    {
        ReadExactly(_scratch.AsSpan(0, 1));
        return _scratch[0];
    }

    public async ValueTask<byte> ReadByteAsync(CancellationToken cancellationToken)
    {
        await ReadExactlyAsync(_scratch.AsMemory(0, 1), cancellationToken).ConfigureAwait(false);
        return _scratch[0];
    }

    public ushort ReadUInt16()
    {
        ReadExactly(_scratch.AsSpan(0, 2));
        return BinaryPrimitives.ReadUInt16LittleEndian(_scratch.AsSpan(0, 2));
    }

    public async ValueTask<ushort> ReadUInt16Async(CancellationToken cancellationToken)
    {
        await ReadExactlyAsync(_scratch.AsMemory(0, 2), cancellationToken).ConfigureAwait(false);
        return BinaryPrimitives.ReadUInt16LittleEndian(_scratch.AsSpan(0, 2));
    }

    public uint ReadUInt32()
    {
        ReadExactly(_scratch.AsSpan(0, 4));
        return BinaryPrimitives.ReadUInt32LittleEndian(_scratch.AsSpan(0, 4));
    }

    public async ValueTask<uint> ReadUInt32Async(CancellationToken cancellationToken)
    {
        await ReadExactlyAsync(_scratch.AsMemory(0, 4), cancellationToken).ConfigureAwait(false);
        return BinaryPrimitives.ReadUInt32LittleEndian(_scratch.AsSpan(0, 4));
    }

    public byte[] ReadBytes(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (count == 0)
            return [];

        byte[] buffer = new byte[count];
        ReadExactly(buffer);
        return buffer;
    }

    public async Task<byte[]> ReadBytesAsync(int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (count == 0)
            return [];

        byte[] buffer = new byte[count];
        await ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
        return buffer;
    }

    public void ReadExactly(Span<byte> destination)
    {
        _stream.ReadExactly(destination);
        _crc = Crc32.Update(_crc, destination);
    }

    public async ValueTask ReadExactlyAsync(Memory<byte> destination, CancellationToken cancellationToken)
    {
        await _stream.ReadExactlyAsync(destination, cancellationToken).ConfigureAwait(false);
        _crc = Crc32.Update(_crc, destination.Span);
    }

    public int[] ReadInt32Array(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (count == 0)
            return [];

        int[] result = new int[count];
        byte[] chunk = ArrayPool<byte>.Shared.Rent(ChunkSizeBytes);
        try
        {
            int index = 0;
            int maxIntsPerChunk = ChunkSizeBytes / sizeof(int);

            while (index < count)
            {
                int batchInts = Math.Min(count - index, maxIntsPerChunk);
                int batchBytes = batchInts * sizeof(int);
                ReadExactly(chunk.AsSpan(0, batchBytes));

                for (int i = 0; i < batchInts; i++)
                    result[index + i] = BinaryPrimitives.ReadInt32LittleEndian(chunk.AsSpan(i * sizeof(int), sizeof(int)));

                index += batchInts;
            }

            return result;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    public async Task<int[]> ReadInt32ArrayAsync(int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (count == 0)
            return [];

        int[] result = new int[count];
        byte[] chunk = ArrayPool<byte>.Shared.Rent(ChunkSizeBytes);
        try
        {
            int index = 0;
            int maxIntsPerChunk = ChunkSizeBytes / sizeof(int);

            while (index < count)
            {
                int batchInts = Math.Min(count - index, maxIntsPerChunk);
                int batchBytes = batchInts * sizeof(int);
                await ReadExactlyAsync(chunk.AsMemory(0, batchBytes), cancellationToken).ConfigureAwait(false);

                for (int i = 0; i < batchInts; i++)
                    result[index + i] = BinaryPrimitives.ReadInt32LittleEndian(chunk.AsSpan(i * sizeof(int), sizeof(int)));

                index += batchInts;
            }

            return result;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    public uint[] ReadUInt32Array(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (count == 0)
            return [];

        uint[] result = new uint[count];
        byte[] chunk = ArrayPool<byte>.Shared.Rent(ChunkSizeBytes);
        try
        {
            int index = 0;
            int maxUIntsPerChunk = ChunkSizeBytes / sizeof(uint);

            while (index < count)
            {
                int batchUInts = Math.Min(count - index, maxUIntsPerChunk);
                int batchBytes = batchUInts * sizeof(uint);
                ReadExactly(chunk.AsSpan(0, batchBytes));

                for (int i = 0; i < batchUInts; i++)
                    result[index + i] = BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(i * sizeof(uint), sizeof(uint)));

                index += batchUInts;
            }

            return result;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    public async Task<uint[]> ReadUInt32ArrayAsync(int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (count == 0)
            return [];

        uint[] result = new uint[count];
        byte[] chunk = ArrayPool<byte>.Shared.Rent(ChunkSizeBytes);
        try
        {
            int index = 0;
            int maxUIntsPerChunk = ChunkSizeBytes / sizeof(uint);

            while (index < count)
            {
                int batchUInts = Math.Min(count - index, maxUIntsPerChunk);
                int batchBytes = batchUInts * sizeof(uint);
                await ReadExactlyAsync(chunk.AsMemory(0, batchBytes), cancellationToken).ConfigureAwait(false);

                for (int i = 0; i < batchUInts; i++)
                    result[index + i] = BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(i * sizeof(uint), sizeof(uint)));

                index += batchUInts;
            }

            return result;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    public ushort[] ReadUInt16Array(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (count == 0)
            return [];

        ushort[] result = new ushort[count];
        byte[] chunk = ArrayPool<byte>.Shared.Rent(ChunkSizeBytes);
        try
        {
            int index = 0;
            int maxShortsPerChunk = ChunkSizeBytes / sizeof(ushort);

            while (index < count)
            {
                int batchShorts = Math.Min(count - index, maxShortsPerChunk);
                int batchBytes = batchShorts * sizeof(ushort);
                ReadExactly(chunk.AsSpan(0, batchBytes));

                for (int i = 0; i < batchShorts; i++)
                    result[index + i] = BinaryPrimitives.ReadUInt16LittleEndian(chunk.AsSpan(i * sizeof(ushort), sizeof(ushort)));

                index += batchShorts;
            }

            return result;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    public async Task<ushort[]> ReadUInt16ArrayAsync(int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (count == 0)
            return [];

        ushort[] result = new ushort[count];
        byte[] chunk = ArrayPool<byte>.Shared.Rent(ChunkSizeBytes);
        try
        {
            int index = 0;
            int maxShortsPerChunk = ChunkSizeBytes / sizeof(ushort);

            while (index < count)
            {
                int batchShorts = Math.Min(count - index, maxShortsPerChunk);
                int batchBytes = batchShorts * sizeof(ushort);
                await ReadExactlyAsync(chunk.AsMemory(0, batchBytes), cancellationToken).ConfigureAwait(false);

                for (int i = 0; i < batchShorts; i++)
                    result[index + i] = BinaryPrimitives.ReadUInt16LittleEndian(chunk.AsSpan(i * sizeof(ushort), sizeof(ushort)));

                index += batchShorts;
            }

            return result;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    public uint FinalizeCrc32() => Crc32.Finalize(_crc);
}
