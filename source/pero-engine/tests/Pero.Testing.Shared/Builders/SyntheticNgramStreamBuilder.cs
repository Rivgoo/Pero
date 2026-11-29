using System.Buffers.Binary;
using System.IO.Compression;
using Pero.Core.Identity;
using Pero.Formats.Checksums;
using Pero.Formats.Hashing;
using Pero.Formats.Ngrams;

namespace Pero.Testing.Shared.Builders;

/// <summary>
/// Builds deterministic Format v2 <c>.perongram</c> binary streams directly in memory
/// using <see cref="NgramHasher"/> and <see cref="Crc32"/>.
/// </summary>
public sealed class SyntheticNgramStreamBuilder
{
    private readonly LanguageCode _language;
    private readonly Dictionary<ulong, byte> _bigrams = [];
    private readonly Dictionary<ulong, byte> _trigrams = [];

    public SyntheticNgramStreamBuilder(LanguageCode? language = null) =>
        _language = language ?? LanguageCode.UkUa;

    public SyntheticNgramStreamBuilder AddBigram(string word1, string word2, byte score)
    {
        ArgumentException.ThrowIfNullOrEmpty(word1);
        ArgumentException.ThrowIfNullOrEmpty(word2);

        ulong hash = NgramHasher.HashBigram(MurmurHash3.Hash(word1), MurmurHash3.Hash(word2));
        if (!_bigrams.TryGetValue(hash, out byte existing) || score > existing)
            _bigrams[hash] = score;

        return this;
    }

    public SyntheticNgramStreamBuilder AddTrigram(string word1, string word2, string word3, byte score)
    {
        ArgumentException.ThrowIfNullOrEmpty(word1);
        ArgumentException.ThrowIfNullOrEmpty(word2);
        ArgumentException.ThrowIfNullOrEmpty(word3);

        ulong hash = NgramHasher.HashTrigram(
            MurmurHash3.Hash(word1),
            MurmurHash3.Hash(word2),
            MurmurHash3.Hash(word3));

        if (!_trigrams.TryGetValue(hash, out byte existing) || score > existing)
            _trigrams[hash] = score;

        return this;
    }

    public MemoryStream BuildCompressedStream() => new(BuildCompressedBytes());

    public byte[] BuildCompressedBytes()
    {
        (int[] biBuckets, uint[] biHashes, byte[] biScores) = BuildSection(_bigrams);
        (int[] triBuckets, uint[] triHashes, byte[] triScores) = BuildSection(_trigrams);

        using var payloadStream = new MemoryStream();
        WriteSection(payloadStream, biBuckets, biHashes, biScores);
        WriteSection(payloadStream, triBuckets, triHashes, triScores);

        byte[] payload = payloadStream.ToArray();
        uint crc32 = Crc32.Compute(payload);

        var header = new NgramBinaryHeaderV2(_language.Value, biHashes.Length, triHashes.Length, crc32);

        using var compressedOutput = new MemoryStream();
        using (var deflate = new DeflateStream(compressedOutput, CompressionLevel.Fastest, leaveOpen: true))
        {
            header.WriteTo(deflate);
            deflate.Write(payload);
        }

        return compressedOutput.ToArray();
    }

    private static (int[] Buckets, uint[] Hashes, byte[] Scores) BuildSection(Dictionary<ulong, byte> entries)
    {
        int[] buckets = new int[NgramFormatConstants.BucketCount];
        if (entries.Count == 0)
            return (buckets, [], []);

        ulong[] sortedKeys = [.. entries.Keys];
        Array.Sort(sortedKeys);

        uint[] hashes = new uint[sortedKeys.Length];
        byte[] scores = new byte[sortedKeys.Length];
        int currentBucket = 0;

        for (int i = 0; i < sortedKeys.Length; i++)
        {
            ulong hash48 = sortedKeys[i];
            (int bucket, uint suffix32) = NgramHasher.SplitFingerprint(hash48);

            while (currentBucket < bucket)
            {
                currentBucket++;
                buckets[currentBucket] = i;
            }

            hashes[i] = suffix32;
            scores[i] = entries[hash48];
        }

        while (currentBucket < NgramFormatConstants.BucketCount - 1)
        {
            currentBucket++;
            buckets[currentBucket] = sortedKeys.Length;
        }

        return (buckets, hashes, scores);
    }

    private static void WriteSection(Stream stream, int[] buckets, uint[] hashes, byte[] scores)
    {
        Span<byte> buf4 = stackalloc byte[4];

        for (int i = 0; i < buckets.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buf4, buckets[i]);
            stream.Write(buf4);
        }

        for (int i = 0; i < hashes.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buf4, hashes[i]);
            stream.Write(buf4);
        }

        stream.Write(scores);
    }
}
