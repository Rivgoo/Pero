using System.Globalization;
using Pero.Formats.Hashing;

namespace Pero.Tests.Formats.Hashing;

public sealed class NgramHasherTests
{
    [Fact]
    public void FingerprintMask48_CoversExactlyLower48Bits()
    {
        NgramHasher.FingerprintMask48.Should().Be((1UL << 48) - 1UL);
        NgramHasher.FingerprintMask48.Should().Be(0x0000FFFFFFFFFFFFUL);
    }

    [Theory]
    [InlineData(0UL, 0UL, 0x9E3779B97F4A7C15UL)]
    [InlineData(1UL, 2UL, 0x9E3779B97F4A7C56UL)]
    public void Mix64_ProducesExactGoldenRatioMixingResult(ulong seed, ulong value, ulong expected)
    {
        NgramHasher.Mix64(seed, value).Should().Be(expected);
    }

    [Fact]
    public void Mix64_MatchesFormulaForExtreme64BitInputs()
    {
        const ulong golden = 0x9E3779B97F4A7C15UL;
        ulong[] inputs = [0UL, 1UL, 0x0123456789ABCDEFUL, 0xFEDCBA9876543210UL, ulong.MaxValue];

        foreach (ulong seed in inputs)
        {
            foreach (ulong val in inputs)
            {
                ulong expected = seed ^ (val + golden + (seed << 6) + (seed >> 2));
                NgramHasher.Mix64(seed, val).Should().Be(expected);
            }
        }
    }

    [Fact]
    public void HashBigramAndTrigram_AlwaysClearTop16Bits()
    {
        var rng = new Random(1337);

        ulong maxBi = NgramHasher.HashBigram(ulong.MaxValue, ulong.MaxValue);
        ulong maxTri = NgramHasher.HashTrigram(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue);
        (maxBi >> 48).Should().Be(0UL);
        (maxTri >> 48).Should().Be(0UL);

        for (int i = 0; i < 200; i++)
        {
            ulong h1 = unchecked((ulong)rng.NextInt64()) | ((ulong)rng.Next() << 32);
            ulong h2 = unchecked((ulong)rng.NextInt64()) | ((ulong)rng.Next() << 32);
            ulong h3 = unchecked((ulong)rng.NextInt64()) | ((ulong)rng.Next() << 32);

            (NgramHasher.HashBigram(h1, h2) >> 48).Should().Be(0UL);
            (NgramHasher.HashTrigram(h1, h2, h3) >> 48).Should().Be(0UL);
        }
    }

    [Theory]
    [InlineData(0UL, 0UL, 1UL)]
    [InlineData(0x1122334455667788UL, 0x99AABBCCDDEEFF00UL, 0x0042UL)]
    public void HashTrigram_PreservesFull64BitIntermediateState_PreventingDefect02Misses(
        ulong h1,
        ulong h2,
        ulong h3)
    {
        ulong intermediate = NgramHasher.Mix64(h1, h2);
        ((intermediate >> 48) & 0b11UL).Should().NotBe(0UL, "precondition requires non-zero bits 48..49 in intermediate bigram hash");

        ulong canonical = NgramHasher.HashTrigram(h1, h2, h3);
        ulong expectedFull64 = NgramHasher.Mix64(intermediate, h3) & NgramHasher.FingerprintMask48;
        ulong buggyMaskedIntermediate = NgramHasher.Mix64(intermediate & NgramHasher.FingerprintMask48, h3) & NgramHasher.FingerprintMask48;

        canonical.Should().Be(expectedFull64);
        canonical.Should().NotBe(buggyMaskedIntermediate);
    }

    [Fact]
    public void HashBigramAndTrigram_StringSpanOverloads_EqualPreHashedOverloads()
    {
        const string w1 = "у";
        const string w2 = "цьому";
        const string w3 = "році";

        ulong h1 = MurmurHash3.Hash(w1);
        ulong h2 = MurmurHash3.Hash(w2);
        ulong h3 = MurmurHash3.Hash(w3);

        NgramHasher.HashBigram(w1.AsSpan(), w2.AsSpan()).Should().Be(NgramHasher.HashBigram(h1, h2));
        NgramHasher.HashTrigram(w1.AsSpan(), w2.AsSpan(), w3.AsSpan()).Should().Be(NgramHasher.HashTrigram(h1, h2, h3));
    }

    [Fact]
    public void HashBigramAndTrigram_AreOrderSensitive()
    {
        ulong biForward = NgramHasher.HashBigram("нова".AsSpan(), "книга".AsSpan());
        ulong biReverse = NgramHasher.HashBigram("книга".AsSpan(), "нова".AsSpan());
        biForward.Should().NotBe(biReverse);

        ulong triA = NgramHasher.HashTrigram("велике".AsSpan(), "місто".AsSpan(), "спить".AsSpan());
        ulong triB = NgramHasher.HashTrigram("спить".AsSpan(), "місто".AsSpan(), "велике".AsSpan());
        triA.Should().NotBe(triB);
    }

    [Fact]
    public void SplitFingerprint_ExtractsBucketAndSuffix32Invertibly()
    {
        var rng = new Random(42);

        VerifySplit(0UL);
        VerifySplit(NgramHasher.FingerprintMask48);
        VerifySplit(ulong.MaxValue);

        for (int i = 0; i < 5000; i++)
        {
            ulong raw = unchecked((ulong)rng.NextInt64()) | ((ulong)rng.Next() << 32);
            VerifySplit(raw);
        }
    }

    [Fact]
    public void HashBigramAndTrigram_DisperseAcrossBucketsWithoutClustering()
    {
        const int sampleSize = 10_000;
        var bigramBuckets = new HashSet<int>(sampleSize);
        var trigramBuckets = new HashSet<int>(sampleSize);

        for (int i = 0; i < sampleSize; i++)
        {
            string w1 = string.Create(CultureInfo.InvariantCulture, $"w{i}");
            string w2 = string.Create(CultureInfo.InvariantCulture, $"n{i * 3 + 1}");
            string w3 = string.Create(CultureInfo.InvariantCulture, $"t{i * 7 + 2}");

            ulong biHash = NgramHasher.HashBigram(w1.AsSpan(), w2.AsSpan());
            ulong triHash = NgramHasher.HashTrigram(w1.AsSpan(), w2.AsSpan(), w3.AsSpan());

            bigramBuckets.Add(NgramHasher.SplitFingerprint(biHash).Bucket);
            trigramBuckets.Add(NgramHasher.SplitFingerprint(triHash).Bucket);
        }

        bigramBuckets.Count.Should().BeGreaterThan(8000);
        trigramBuckets.Count.Should().BeGreaterThan(8000);
    }

    private static void VerifySplit(ulong rawHash)
    {
        (int bucket, uint suffix32) = NgramHasher.SplitFingerprint(rawHash);
        bucket.Should().BeInRange(0, 65_535);

        ulong reconstructed = (((ulong)bucket) << 32) | suffix32;
        reconstructed.Should().Be(rawHash & NgramHasher.FingerprintMask48);
    }
}
