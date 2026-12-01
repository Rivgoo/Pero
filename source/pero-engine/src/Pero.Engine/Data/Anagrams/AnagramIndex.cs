using System.IO.Compression;
using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Formats.Anagrams;
using Pero.Formats.Headers;

namespace Pero.Engine.Data.Anagrams;

/// <summary>
/// Thread-safe, read-only Format v1 bucketed anagram signature index delivering O(1) bucket jump +
/// exact sorted-character collision verification with zero allocations on misses.
/// </summary>
public sealed class AnagramIndex
{
    private const string ArtifactName = "anagrams.peroanagram";

    private readonly int[] _buckets;
    private readonly uint[] _suffixHashes;
    private readonly uint[] _formOffsets;
    private readonly byte[] _formByteLengths;
    private readonly byte[] _stringPool;

    private AnagramIndex(
        AnagramModelMetadata metadata,
        int[] buckets,
        uint[] suffixHashes,
        uint[] formOffsets,
        byte[] formByteLengths,
        byte[] stringPool)
    {
        Metadata = metadata;
        _buckets = buckets;
        _suffixHashes = suffixHashes;
        _formOffsets = formOffsets;
        _formByteLengths = formByteLengths;
        _stringPool = stringPool;
    }

    public AnagramModelMetadata Metadata { get; }
    public bool IsEmpty => Metadata.EntryCount == 0;

    public static AnagramIndex Empty(LanguageCode language) =>
        new(
            new AnagramModelMetadata(language, 0, AnagramFormatConstants.FormatVersion),
            [],
            [],
            [],
            [],
            []);

    public static Result<AnagramIndex> Load(Stream inputStream, LanguageCode? expectedLanguage = null)
    {
        ArgumentNullException.ThrowIfNull(inputStream);

        try
        {
            using var deflateStream = new DeflateStream(inputStream, CompressionMode.Decompress, leaveOpen: true);

            Result<AnagramBinaryHeaderV1> headerResult = ValidateHeader(
                AnagramBinaryHeaderV1.ReadFrom(deflateStream),
                expectedLanguage);

            if (headerResult.IsFailure)
                return headerResult.ToFailure<AnagramIndex>();

            AnagramBinaryHeaderV1 header = headerResult.Value;
            var reader = new Crc32PayloadReader(deflateStream);

            int[] buckets = reader.ReadInt32Array(AnagramFormatConstants.BucketCount);
            uint[] suffixHashes = reader.ReadUInt32Array(header.EntryCount);
            uint[] formOffsets = reader.ReadUInt32Array(header.EntryCount);
            byte[] formByteLengths = reader.ReadBytes(header.EntryCount);
            int stringPoolBytes = checked((int)reader.ReadUInt32());
            byte[] stringPool = reader.ReadBytes(stringPoolBytes);

            return FinalizeAndValidate(
                header,
                buckets,
                suffixHashes,
                formOffsets,
                formByteLengths,
                stringPool,
                reader.FinalizeCrc32());
        }
        catch (EndOfStreamException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Unexpected end of compressed stream: {ex.Message}");
        }
        catch (InvalidDataException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Invalid deflate stream data: {ex.Message}");
        }
        catch (OverflowException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Binary payload size exceeds runtime capacity: {ex.Message}");
        }
        catch (IOException ex)
        {
            return EngineErrors.ResourceReadFailed(ArtifactName, ex.Message);
        }
    }

    public static async Task<Result<AnagramIndex>> LoadAsync(
        Stream inputStream,
        LanguageCode? expectedLanguage = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputStream);

        if (cancellationToken.IsCancellationRequested)
            return EngineErrors.AnalysisCancelled();

        try
        {
            await using var deflateStream = new DeflateStream(inputStream, CompressionMode.Decompress, leaveOpen: true);

            byte[] headerBuffer = new byte[AnagramFormatConstants.HeaderSizeBytes];
            int headerRead = await deflateStream.ReadAtLeastAsync(
                headerBuffer,
                AnagramFormatConstants.HeaderSizeBytes,
                throwOnEndOfStream: false,
                cancellationToken).ConfigureAwait(false);

            HeaderParseOutcome<AnagramBinaryHeaderV1> rawOutcome = headerRead < AnagramFormatConstants.HeaderSizeBytes
                ? new HeaderParseOutcome<AnagramBinaryHeaderV1>(
                    HeaderParseStatus.Truncated,
                    default,
                    DiagnosticMessage: $"Expected {AnagramFormatConstants.HeaderSizeBytes}-byte Anagram header, got {headerRead} bytes.")
                : AnagramBinaryHeaderV1.ReadFrom(headerBuffer);

            Result<AnagramBinaryHeaderV1> headerResult = ValidateHeader(rawOutcome, expectedLanguage);
            if (headerResult.IsFailure)
                return headerResult.ToFailure<AnagramIndex>();

            AnagramBinaryHeaderV1 header = headerResult.Value;
            var reader = new Crc32PayloadReader(deflateStream);

            int[] buckets = await reader.ReadInt32ArrayAsync(AnagramFormatConstants.BucketCount, cancellationToken).ConfigureAwait(false);
            uint[] suffixHashes = await reader.ReadUInt32ArrayAsync(header.EntryCount, cancellationToken).ConfigureAwait(false);
            uint[] formOffsets = await reader.ReadUInt32ArrayAsync(header.EntryCount, cancellationToken).ConfigureAwait(false);
            byte[] formByteLengths = await reader.ReadBytesAsync(header.EntryCount, cancellationToken).ConfigureAwait(false);
            int stringPoolBytes = checked((int)await reader.ReadUInt32Async(cancellationToken).ConfigureAwait(false));
            byte[] stringPool = await reader.ReadBytesAsync(stringPoolBytes, cancellationToken).ConfigureAwait(false);

            return FinalizeAndValidate(
                header,
                buckets,
                suffixHashes,
                formOffsets,
                formByteLengths,
                stringPool,
                reader.FinalizeCrc32());
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (EndOfStreamException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Unexpected end of compressed stream: {ex.Message}");
        }
        catch (InvalidDataException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Invalid deflate stream data: {ex.Message}");
        }
        catch (OverflowException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Binary payload size exceeds runtime capacity: {ex.Message}");
        }
        catch (IOException ex)
        {
            return EngineErrors.ResourceReadFailed(ArtifactName, ex.Message);
        }
    }

    public void LookupByWord(ReadOnlySpan<char> word, ICollection<string> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (IsEmpty || word.IsEmpty || word.Length > AnagramSignatureHasher.MaxStackWordLength)
            return;

        Span<char> sorted = stackalloc char[word.Length];
        word.CopyTo(sorted);
        AnagramSignatureHasher.SortCharacters(sorted);
        LookupBySortedSignature(sorted, destination);
    }

    public void LookupBySortedSignature(ReadOnlySpan<char> sortedChars, ICollection<string> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (IsEmpty || sortedChars.IsEmpty || sortedChars.Length > AnagramSignatureHasher.MaxStackWordLength)
            return;

        ulong hash48 = AnagramSignatureHasher.ComputeFromSorted(sortedChars);
        (int bucket, uint targetSuffix32) = AnagramSignatureHasher.SplitFingerprint(hash48);

        int start = _buckets[bucket];
        int end = _buckets[bucket + 1];
        int length = end - start;
        if (length <= 0)
            return;

        int hitIndex = Array.BinarySearch(_suffixHashes, start, length, targetSuffix32);
        if (hitIndex < 0)
            return;

        int first = hitIndex;
        while (first > start && _suffixHashes[first - 1] == targetSuffix32)
            first--;

        Span<char> decoded = stackalloc char[AnagramFormatConstants.MaxIndexedFormUtf8Bytes];
        Span<char> sortedCandidate = stackalloc char[sortedChars.Length];

        for (int idx = first; idx < end && _suffixHashes[idx] == targetSuffix32; idx++)
        {
            int byteOffset = (int)_formOffsets[idx];
            int byteLength = _formByteLengths[idx];
            int charCount = Encoding.UTF8.GetChars(_stringPool.AsSpan(byteOffset, byteLength), decoded);

            if (charCount != sortedChars.Length)
                continue;

            ReadOnlySpan<char> candidateSpan = decoded[..charCount];
            candidateSpan.CopyTo(sortedCandidate);
            AnagramSignatureHasher.SortCharacters(sortedCandidate);

            if (sortedCandidate.SequenceEqual(sortedChars))
                destination.Add(candidateSpan.ToString());
        }
    }

    private static Result<AnagramBinaryHeaderV1> ValidateHeader(
        HeaderParseOutcome<AnagramBinaryHeaderV1> outcome,
        LanguageCode? expectedLanguage)
    {
        if (!outcome.IsSuccess)
        {
            return outcome.Status == HeaderParseStatus.UnsupportedVersion
                ? EngineErrors.UnsupportedBinaryVersion(ArtifactName, outcome.FoundVersion, AnagramFormatConstants.FormatVersion)
                : EngineErrors.CorruptedBinary(ArtifactName, outcome.DiagnosticMessage ?? "Invalid Anagram header.");
        }

        Result<LanguageCode> parsedLang = LanguageCode.Parse(outcome.Header.LanguageCode);
        if (parsedLang.IsFailure)
            return EngineErrors.CorruptedBinary(ArtifactName, $"Invalid header language code '{outcome.Header.LanguageCode}'.");

        if (expectedLanguage.HasValue && parsedLang.Value != expectedLanguage.Value)
        {
            return EngineErrors.CorruptedBinary(
                ArtifactName,
                $"Expected anagram index language '{expectedLanguage.Value}', but found '{parsedLang.Value}'.");
        }

        return Result<AnagramBinaryHeaderV1>.Ok(outcome.Header);
    }

    private static Result<AnagramIndex> FinalizeAndValidate(
        AnagramBinaryHeaderV1 header,
        int[] buckets,
        uint[] suffixHashes,
        uint[] formOffsets,
        byte[] formByteLengths,
        byte[] stringPool,
        uint actualCrc)
    {
        if (actualCrc != header.PayloadCrc32)
            return EngineErrors.ChecksumMismatch(ArtifactName, header.PayloadCrc32, actualCrc);

        if (!ValidateBuckets(buckets, header.EntryCount, out string? bucketError))
            return EngineErrors.CorruptedBinary(ArtifactName, bucketError!);

        if (!ValidateEntries(buckets, suffixHashes, formOffsets, formByteLengths, stringPool.Length, out string? entryError))
            return EngineErrors.CorruptedBinary(ArtifactName, entryError!);

        LanguageCode language = LanguageCode.Parse(header.LanguageCode).Value;
        var metadata = new AnagramModelMetadata(language, header.EntryCount, AnagramFormatConstants.FormatVersion);

        return Result<AnagramIndex>.Ok(new AnagramIndex(
            metadata,
            buckets,
            suffixHashes,
            formOffsets,
            formByteLengths,
            stringPool));
    }

    private static bool ValidateBuckets(int[] buckets, int entryCount, out string? error)
    {
        if (buckets.Length != AnagramFormatConstants.BucketCount)
        {
            error = $"Invalid anagram bucket array length {buckets.Length}.";
            return false;
        }

        if (buckets[0] != 0 || buckets[^1] != entryCount)
        {
            error = $"Invalid anagram sentinel bucket bounds (start={buckets[0]}, end={buckets[^1]}, expected={entryCount}).";
            return false;
        }

        for (int i = 1; i < buckets.Length; i++)
        {
            if (buckets[i] < buckets[i - 1])
            {
                error = $"Non-monotonic anagram bucket offset at index {i}: {buckets[i]} < {buckets[i - 1]}.";
                return false;
            }
        }

        error = null;
        return true;
    }

    private static bool ValidateEntries(
        int[] buckets,
        uint[] suffixHashes,
        uint[] formOffsets,
        byte[] formByteLengths,
        int stringPoolLength,
        out string? error)
    {
        for (int i = 0; i < formOffsets.Length; i++)
        {
            ulong endOffset = (ulong)formOffsets[i] + formByteLengths[i];
            if (endOffset > (ulong)stringPoolLength)
            {
                error = $"Anagram entry #{i} string slice [{formOffsets[i]}..{endOffset}) exceeds string pool length {stringPoolLength}.";
                return false;
            }
        }

        for (int b = 0; b < buckets.Length - 1; b++)
        {
            int start = buckets[b];
            int end = buckets[b + 1];
            for (int i = start + 1; i < end; i++)
            {
                if (suffixHashes[i] < suffixHashes[i - 1])
                {
                    error = $"Unsorted anagram suffix hashes in bucket {b} at index {i}.";
                    return false;
                }
            }
        }

        error = null;
        return true;
    }
}
