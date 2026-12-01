using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Pero.Core.Identity;
using Pero.Formats.Anagrams;
using Pero.Formats.Checksums;

namespace Pero.Testing.Shared.Builders;

/// <summary>
/// Builds deterministic Format v1 <c>.peroanagram</c> binary streams directly in memory using only
/// <c>Pero.Formats</c>, keeping <c>Pero.Tests.Engine</c> decoupled from <c>Pero.Tools.Compiler</c>.
/// </summary>
public sealed class SyntheticAnagramStreamBuilder
{
    private readonly LanguageCode _language;
    private readonly HashSet<string> _forms = new(StringComparer.Ordinal);

    public SyntheticAnagramStreamBuilder(LanguageCode? language = null) =>
        _language = language ?? LanguageCode.UkUa;

    public SyntheticAnagramStreamBuilder AddWord(string form)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(form);
        _forms.Add(form);
        return this;
    }

    public SyntheticAnagramStreamBuilder AddWords(params string[] forms)
    {
        ArgumentNullException.ThrowIfNull(forms);
        foreach (string form in forms)
            AddWord(form);

        return this;
    }

    public MemoryStream BuildCompressedStream() => new(BuildCompressedBytes());

    public byte[] BuildCompressedBytes()
    {
        var entries = new (ulong Sig48, string Form)[_forms.Count];
        int idx = 0;
        foreach (string form in _forms)
            entries[idx++] = (AnagramSignatureHasher.ComputeFromWord(form.AsSpan()), form);

        Array.Sort(entries, static (a, b) =>
        {
            int hashCmp = a.Sig48.CompareTo(b.Sig48);
            return hashCmp != 0 ? hashCmp : string.CompareOrdinal(a.Form, b.Form);
        });

        int count = entries.Length;
        int[] buckets = new int[AnagramFormatConstants.BucketCount];
        uint[] suffixHashes = new uint[count];
        uint[] formOffsets = new uint[count];
        byte[] formByteLengths = new byte[count];
        using var pool = new MemoryStream();

        int currentBucket = 0;
        for (int i = 0; i < count; i++)
        {
            (int bucket, uint suffix32) = AnagramSignatureHasher.SplitFingerprint(entries[i].Sig48);
            while (currentBucket < bucket)
            {
                currentBucket++;
                buckets[currentBucket] = i;
            }

            byte[] utf8 = Encoding.UTF8.GetBytes(entries[i].Form);
            suffixHashes[i] = suffix32;
            formOffsets[i] = checked((uint)pool.Length);
            formByteLengths[i] = checked((byte)utf8.Length);
            pool.Write(utf8);
        }

        while (currentBucket < AnagramFormatConstants.BucketCount - 1)
        {
            currentBucket++;
            buckets[currentBucket] = count;
        }

        using var payloadStream = new MemoryStream();
        Span<byte> buf4 = stackalloc byte[4];

        for (int i = 0; i < buckets.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buf4, buckets[i]);
            payloadStream.Write(buf4);
        }

        for (int i = 0; i < suffixHashes.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buf4, suffixHashes[i]);
            payloadStream.Write(buf4);
        }

        for (int i = 0; i < formOffsets.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buf4, formOffsets[i]);
            payloadStream.Write(buf4);
        }

        payloadStream.Write(formByteLengths);

        byte[] poolBytes = pool.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(buf4, checked((uint)poolBytes.Length));
        payloadStream.Write(buf4);
        payloadStream.Write(poolBytes);

        byte[] payload = payloadStream.ToArray();
        uint crc32 = Crc32.Compute(payload);
        var header = new AnagramBinaryHeaderV1(_language.Value, count, crc32);

        using var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            header.WriteTo(deflate);
            deflate.Write(payload);
        }

        return compressed.ToArray();
    }
}
