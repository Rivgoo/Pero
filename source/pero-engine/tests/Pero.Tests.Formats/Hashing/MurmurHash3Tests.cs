using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using Pero.Formats.Hashing;

namespace Pero.Tests.Formats.Hashing;

public sealed class MurmurHash3Tests
{
    [Fact]
    public void Hash_NullString_ThrowsArgumentNullException()
    {
        Action act = () => MurmurHash3.Hash((string)null!);
        act.Should().ThrowExactly<ArgumentNullException>().WithParameterName("text");
    }

    [Fact]
    public void Hash_EmptyInputs_ReturnZeroAcrossAllOverloads()
    {
        MurmurHash3.Hash(string.Empty).Should().Be(0UL);
        MurmurHash3.Hash(ReadOnlySpan<char>.Empty).Should().Be(0UL);
        MurmurHash3.Hash(ReadOnlySpan<byte>.Empty).Should().Be(0UL);
    }

    [Fact]
    public void Hash_AllLengthsFromZeroThroughThirtyFive_MatchIndependentLoopOracle()
    {
        byte[] fullBuffer = CreateDeterministicBytes(35);

        for (int length = 0; length <= fullBuffer.Length; length++)
        {
            ReadOnlySpan<byte> slice = fullBuffer.AsSpan(0, length);
            ulong actual = MurmurHash3.Hash(slice);
            ulong expected = ComputeScalarReferenceOracle(slice);

            actual.Should().Be(expected, $"MurmurHash3 tail/block logic mismatch at byte length {length}.");
        }
    }

    [Fact]
    public void Hash_SingleBitFlipAtEveryBytePositionInMultiBlockAndTail_ChangesOutput()
    {
        byte[] payload = CreateDeterministicBytes(35);
        ulong baseline = MurmurHash3.Hash(payload);

        for (int byteIndex = 0; byteIndex < payload.Length; byteIndex++)
        {
            payload[byteIndex] ^= 0x01;
            ulong mutated = MurmurHash3.Hash(payload);
            mutated.Should().NotBe(baseline, $"mutating byte index {byteIndex} in 35-byte buffer (2 blocks + tail 3) must alter hash.");
            payload[byteIndex] ^= 0x01;
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(170)]
    [InlineData(171)]
    [InlineData(350)]
    [InlineData(800)]
    public void Hash_StringAndSpanOverloads_MatchUtf8BytesAcrossStackallocAndArrayPoolThresholds(int charLength)
    {
        string text = BuildMixedUkrainianAndAsciiText(charLength);
        byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(text);

        ulong fromString = MurmurHash3.Hash(text);
        ulong fromSpan = MurmurHash3.Hash(text.AsSpan());
        ulong fromBytes = MurmurHash3.Hash(utf8);

        fromString.Should().Be(fromBytes);
        fromSpan.Should().Be(fromBytes);
        fromString.Should().NotBe(0UL);
    }

    [Fact]
    public void Hash_UnicodeSurrogatesAndUkrainianApostrophes_RemainDistinctAndDeterministic()
    {
        string straight = "м'яч 🚀";
        string typographic = "м’яч 🚀";
        string modifierLetter = "мʼяч 🚀";

        ulong h1 = MurmurHash3.Hash(straight);
        ulong h2 = MurmurHash3.Hash(typographic);
        ulong h3 = MurmurHash3.Hash(modifierLetter);

        h1.Should().Be(MurmurHash3.Hash(System.Text.Encoding.UTF8.GetBytes(straight)));
        h2.Should().Be(MurmurHash3.Hash(System.Text.Encoding.UTF8.GetBytes(typographic)));
        h3.Should().Be(MurmurHash3.Hash(System.Text.Encoding.UTF8.GetBytes(modifierLetter)));

        h1.Should().NotBe(h2);
        h2.Should().NotBe(h3);
        h1.Should().NotBe(h3);
    }

    [Fact]
    public void Hash_SequentialUkrainianTokens_ProduceUniqueFingerprints()
    {
        const int sampleCount = 2000;
        var hashes = new ulong[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            string word = string.Create(CultureInfo.InvariantCulture, $"слово_{i}");
            hashes[i] = MurmurHash3.Hash(word.AsSpan());
        }

        hashes.Should().OnlyHaveUniqueItems();
    }

    private static ulong ComputeScalarReferenceOracle(ReadOnlySpan<byte> data)
    {
        const ulong c1 = 0x87C37B91114253D5UL;
        const ulong c2 = 0x4CF5AD432745937FUL;

        ulong h1 = 0UL;
        ulong h2 = 0UL;
        int blockCount = data.Length / 16;

        for (int b = 0; b < blockCount; b++)
        {
            int offset = b * 16;
            ulong k1 = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(offset, 8));
            ulong k2 = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(offset + 8, 8));

            k1 *= c1;
            k1 = BitOperations.RotateLeft(k1, 31);
            k1 *= c2;
            h1 ^= k1;
            h1 = BitOperations.RotateLeft(h1, 27);
            h1 += h2;
            h1 = (h1 * 5) + 0x52DCE729UL;

            k2 *= c2;
            k2 = BitOperations.RotateLeft(k2, 33);
            k2 *= c1;
            h2 ^= k2;
            h2 = BitOperations.RotateLeft(h2, 31);
            h2 += h1;
            h2 = (h2 * 5) + 0x38495AB5UL;
        }

        int tailStart = blockCount * 16;
        int rem = data.Length - tailStart;
        ulong tk1 = 0UL;
        ulong tk2 = 0UL;

        int lowBytes = Math.Min(rem, 8);
        for (int i = 0; i < lowBytes; i++)
            tk1 |= (ulong)data[tailStart + i] << (i * 8);

        for (int i = 8; i < rem; i++)
            tk2 |= (ulong)data[tailStart + i] << ((i - 8) * 8);

        if (rem > 8)
        {
            tk2 *= c2;
            tk2 = BitOperations.RotateLeft(tk2, 33);
            tk2 *= c1;
            h2 ^= tk2;
        }

        if (rem > 0)
        {
            tk1 *= c1;
            tk1 = BitOperations.RotateLeft(tk1, 31);
            tk1 *= c2;
            h1 ^= tk1;
        }

        h1 ^= (ulong)data.Length;
        h2 ^= (ulong)data.Length;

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

    private static byte[] CreateDeterministicBytes(int length)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < length; i++)
            bytes[i] = (byte)(((i * 37) + 11) & 0xFF);

        return bytes;
    }

    private static string BuildMixedUkrainianAndAsciiText(int charLength)
    {
        const string alphabet = "абвгґдеєжзиіїйклмнопрстуфхцчшщьюя'abc123";
        var chars = new char[charLength];
        for (int i = 0; i < charLength; i++)
            chars[i] = alphabet[(i * 7) % alphabet.Length];

        return new string(chars);
    }
}
