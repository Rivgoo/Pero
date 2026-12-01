using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Guards;
using Pero.Core.Common.Results;
using Pero.Formats.Anagrams;
using Pero.Formats.Checksums;
using Pero.Tools.Compiler.Errors;
using Pero.Tools.Compiler.Models;

namespace Pero.Tools.Compiler.Services;

/// <summary>
/// Compiles surface-form vocabularies into compact, Deflate-compressed, IEEE CRC-32-verified
/// Format v1 <c>.peroanagram</c> bucketed signature indices for O(1) permutation recovery.
/// </summary>
public sealed class AnagramIndexCompiler
{
    private const int CancelCheckStride = 8_192;

    public Result<AnagramBuildStatistics> Compile(
        IEnumerable<(string Word, byte Frequency)> entries,
        Stream outputStream,
        AnagramBuildOptions options,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(entries);
        Guard.NotNull(outputStream);
        Guard.NotNull(options);

        Result validation = options.Validate();
        if (validation.IsFailure)
            return validation.ToFailure<AnagramBuildStatistics>();

        if (!outputStream.CanWrite)
            return CompilerErrors.NonWritableStream();

        var stopwatch = Stopwatch.StartNew();

        try
        {
            Dictionary<string, byte> filtered = FilterAndDeduplicate(entries, options, cancellationToken);
            List<string> selectedForms = SelectTopForms(filtered, options.MaxEntries);

            var indexed = new (ulong Sig48, string Form)[selectedForms.Count];
            for (int i = 0; i < selectedForms.Count; i++)
            {
                if ((i & (CancelCheckStride - 1)) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                string form = selectedForms[i];
                indexed[i] = (AnagramSignatureHasher.ComputeFromWord(form.AsSpan()), form);
            }

            Array.Sort(indexed, static (a, b) =>
            {
                int hashCmp = a.Sig48.CompareTo(b.Sig48);
                return hashCmp != 0 ? hashCmp : string.CompareOrdinal(a.Form, b.Form);
            });

            int count = indexed.Length;
            int[] buckets = new int[AnagramFormatConstants.BucketCount];
            uint[] suffixHashes = new uint[count];
            uint[] formOffsets = new uint[count];
            byte[] formByteLengths = new byte[count];

            using var stringPool = new MemoryStream(count * 16);
            int currentBucket = 0;
            int uniqueSignatureCount = 0;
            ulong prevSig = ulong.MaxValue;
            Span<byte> utf8Scratch = stackalloc byte[AnagramFormatConstants.MaxIndexedFormUtf8Bytes];

            for (int i = 0; i < count; i++)
            {
                if ((i & (CancelCheckStride - 1)) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                (ulong sig48, string form) = indexed[i];
                if (sig48 != prevSig)
                {
                    uniqueSignatureCount++;
                    prevSig = sig48;
                }

                (int bucket, uint suffix32) = AnagramSignatureHasher.SplitFingerprint(sig48);
                while (currentBucket < bucket)
                {
                    currentBucket++;
                    buckets[currentBucket] = i;
                }

                int utf8Len = Encoding.UTF8.GetBytes(form.AsSpan(), utf8Scratch);
                suffixHashes[i] = suffix32;
                formOffsets[i] = checked((uint)stringPool.Length);
                formByteLengths[i] = checked((byte)utf8Len);
                stringPool.Write(utf8Scratch[..utf8Len]);
            }

            while (currentBucket < AnagramFormatConstants.BucketCount - 1)
            {
                currentBucket++;
                buckets[currentBucket] = count;
            }

            int poolLength = checked((int)stringPool.Length);
            long payloadCapacity =
                ((long)buckets.Length * sizeof(int)) +
                ((long)count * (sizeof(uint) + sizeof(uint) + sizeof(byte))) +
                sizeof(uint) +
                poolLength;

            using var payloadStream = new MemoryStream(checked((int)payloadCapacity));
            WritePayload(payloadStream, buckets, suffixHashes, formOffsets, formByteLengths, stringPool);

            if (!payloadStream.TryGetBuffer(out ArraySegment<byte> payloadSegment))
                return CompilerErrors.IoFailure("AnagramSerialize", "Unable to access serialized payload buffer.");

            ReadOnlySpan<byte> payloadSpan = payloadSegment.AsSpan(0, checked((int)payloadStream.Length));
            uint payloadCrc32 = Crc32.Compute(payloadSpan);

            var header = new AnagramBinaryHeaderV1(options.Language.Value, count, payloadCrc32);

            using (var deflateStream = new DeflateStream(outputStream, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                header.WriteTo(deflateStream);
                deflateStream.Write(payloadSpan);
            }

            stopwatch.Stop();

            return Result<AnagramBuildStatistics>.Ok(new AnagramBuildStatistics(
                options.Language,
                count,
                uniqueSignatureCount,
                poolLength,
                payloadCrc32,
                stopwatch.Elapsed));
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure("AnagramCompile", ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return CompilerErrors.IoFailure("AnagramCompile", ex.Message);
        }
    }

    private static Dictionary<string, byte> FilterAndDeduplicate(
        IEnumerable<(string Word, byte Frequency)> entries,
        AnagramBuildOptions options,
        CancellationToken cancellationToken)
    {
        CultureInfo culture = options.EffectiveCulture;
        var map = new Dictionary<string, byte>(StringComparer.Ordinal);
        int seen = 0;

        foreach ((string rawWord, byte freq) in entries)
        {
            if ((++seen & (CancelCheckStride - 1)) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            if (freq < options.MinFrequency || string.IsNullOrWhiteSpace(rawWord))
                continue;

            string normalized = NormalizeWord(rawWord.Trim(), options.LowercaseEntries, options.NormalizeApostrophes, culture);
            if (normalized.Length < options.MinWordLength || normalized.Length > options.MaxWordLength)
                continue;

            if (ContainsWhitespace(normalized.AsSpan()))
                continue;

            if (Encoding.UTF8.GetByteCount(normalized) > AnagramFormatConstants.MaxIndexedFormUtf8Bytes)
                continue;

            if (!map.TryGetValue(normalized, out byte existing) || freq > existing)
                map[normalized] = freq;
        }

        return map;
    }

    private static List<string> SelectTopForms(Dictionary<string, byte> map, int maxEntries)
    {
        if (map.Count <= maxEntries)
            return [.. map.Keys];

        var ranked = new List<(string Form, byte Freq)>(map.Count);
        foreach ((string form, byte freq) in map)
            ranked.Add((form, freq));

        ranked.Sort(static (a, b) =>
        {
            int freqCmp = b.Freq.CompareTo(a.Freq);
            if (freqCmp != 0)
                return freqCmp;

            int lenCmp = a.Form.Length.CompareTo(b.Form.Length);
            if (lenCmp != 0)
                return lenCmp;

            return string.CompareOrdinal(a.Form, b.Form);
        });

        var selected = new List<string>(maxEntries);
        for (int i = 0; i < maxEntries; i++)
            selected.Add(ranked[i].Form);

        return selected;
    }

    private static void WritePayload(
        MemoryStream destination,
        int[] buckets,
        uint[] suffixHashes,
        uint[] formOffsets,
        byte[] formByteLengths,
        MemoryStream stringPool)
    {
        Span<byte> buf4 = stackalloc byte[4];

        for (int i = 0; i < buckets.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buf4, buckets[i]);
            destination.Write(buf4);
        }

        for (int i = 0; i < suffixHashes.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buf4, suffixHashes[i]);
            destination.Write(buf4);
        }

        for (int i = 0; i < formOffsets.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buf4, formOffsets[i]);
            destination.Write(buf4);
        }

        destination.Write(formByteLengths);

        int poolLen = checked((int)stringPool.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(buf4, checked((uint)poolLen));
        destination.Write(buf4);

        if (poolLen > 0 && stringPool.TryGetBuffer(out ArraySegment<byte> poolSeg))
            destination.Write(poolSeg.AsSpan(0, poolLen));
    }

    private static string NormalizeWord(string word, bool lowercase, bool normalizeApostrophes, CultureInfo culture)
    {
        string result = lowercase ? word.ToLower(culture) : word;
        if (normalizeApostrophes)
            result = result.Replace('’', '\'').Replace('ʼ', '\'');

        return result;
    }

    private static bool ContainsWhitespace(ReadOnlySpan<char> span)
    {
        for (int i = 0; i < span.Length; i++)
        {
            if (char.IsWhiteSpace(span[i]))
                return true;
        }

        return false;
    }
}
