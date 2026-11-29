using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Pero.Formats.Hashing;

/// <summary>
/// Zero-allocation MurmurHash3 x64-128 (low 64-bit output) using alignment-safe little-endian reads.
/// Shared identically between offline binary compilers and runtime engines.
/// </summary>
public static class MurmurHash3
{
    private const ulong C1 = 0x87C37B91114253D5UL;
    private const ulong C2 = 0x4CF5AD432745937FUL;
    private const int StackAllocByteLimit = 512;

    public static ulong Hash(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Hash(text.AsSpan());
    }

    public static ulong Hash(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
            return Hash(ReadOnlySpan<byte>.Empty);

        int maxByteCount = System.Text.Encoding.UTF8.GetMaxByteCount(text.Length);
        if (maxByteCount <= StackAllocByteLimit)
        {
            Span<byte> stackBuffer = stackalloc byte[maxByteCount];
            int written = System.Text.Encoding.UTF8.GetBytes(text, stackBuffer);
            return Hash(stackBuffer[..written]);
        }

        byte[] rented = ArrayPool<byte>.Shared.Rent(maxByteCount);
        try
        {
            int written = System.Text.Encoding.UTF8.GetBytes(text, rented);
            return Hash(rented.AsSpan(0, written));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    public static ulong Hash(ReadOnlySpan<byte> data)
    {
        ulong h1 = 0;
        ulong h2 = 0;
        int length = data.Length;
        int blockCount = length / 16;

        for (int i = 0; i < blockCount; i++)
        {
            int offset = i * 16;
            ulong k1 = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(offset, 8));
            ulong k2 = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(offset + 8, 8));

            k1 *= C1;
            k1 = BitOperations.RotateLeft(k1, 31);
            k1 *= C2;
            h1 ^= k1;

            h1 = BitOperations.RotateLeft(h1, 27);
            h1 += h2;
            h1 = (h1 * 5) + 0x52DCE729UL;

            k2 *= C2;
            k2 = BitOperations.RotateLeft(k2, 33);
            k2 *= C1;
            h2 ^= k2;

            h2 = BitOperations.RotateLeft(h2, 31);
            h2 += h1;
            h2 = (h2 * 5) + 0x38495AB5UL;
        }

        int tailIndex = blockCount * 16;
        ulong tailK1 = 0;
        ulong tailK2 = 0;

        switch (length & 15)
        {
            case 15: tailK2 ^= (ulong)data[tailIndex + 14] << 48; goto case 14;
            case 14: tailK2 ^= (ulong)data[tailIndex + 13] << 40; goto case 13;
            case 13: tailK2 ^= (ulong)data[tailIndex + 12] << 32; goto case 12;
            case 12: tailK2 ^= (ulong)data[tailIndex + 11] << 24; goto case 11;
            case 11: tailK2 ^= (ulong)data[tailIndex + 10] << 16; goto case 10;
            case 10: tailK2 ^= (ulong)data[tailIndex + 9] << 8; goto case 9;
            case 9:
                tailK2 ^= data[tailIndex + 8];
                tailK2 *= C2;
                tailK2 = BitOperations.RotateLeft(tailK2, 33);
                tailK2 *= C1;
                h2 ^= tailK2;
                goto case 8;
            case 8: tailK1 ^= (ulong)data[tailIndex + 7] << 56; goto case 7;
            case 7: tailK1 ^= (ulong)data[tailIndex + 6] << 48; goto case 6;
            case 6: tailK1 ^= (ulong)data[tailIndex + 5] << 40; goto case 5;
            case 5: tailK1 ^= (ulong)data[tailIndex + 4] << 32; goto case 4;
            case 4: tailK1 ^= (ulong)data[tailIndex + 3] << 24; goto case 3;
            case 3: tailK1 ^= (ulong)data[tailIndex + 2] << 16; goto case 2;
            case 2: tailK1 ^= (ulong)data[tailIndex + 1] << 8; goto case 1;
            case 1:
                tailK1 ^= data[tailIndex];
                tailK1 *= C1;
                tailK1 = BitOperations.RotateLeft(tailK1, 31);
                tailK1 *= C2;
                h1 ^= tailK1;
                break;
        }

        h1 ^= (ulong)length;
        h2 ^= (ulong)length;

        h1 += h2;
        h2 += h1;

        h1 = FMix64(h1);
        h2 = FMix64(h2);

        h1 += h2;
        return h1;
    }

    private static ulong FMix64(ulong k)
    {
        k ^= k >> 33;
        k *= 0xFF51AFD7ED558CCDUL;
        k ^= k >> 33;
        k *= 0xC4CEB9FE1A85EC53UL;
        k ^= k >> 33;
        return k;
    }
}
