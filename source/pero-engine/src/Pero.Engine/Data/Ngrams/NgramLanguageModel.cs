using System.IO.Compression;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Formats.Hashing;
using Pero.Formats.Headers;
using Pero.Formats.Ngrams;

namespace Pero.Engine.Data.Ngrams;

/// <summary>
/// Thread-safe, read-only Format v2 bucketed N-gram language model powered by <see cref="NgramHasher"/>.
/// Guarantees identical hashing semantics between offline corpus compilation and runtime evaluation.
/// </summary>
public sealed class NgramLanguageModel
{
    private const string ArtifactName = "ngrams.perongram";

    private readonly int[] _bigramBuckets;
    private readonly uint[] _bigramHashes;
    private readonly byte[] _bigramScores;

    private readonly int[] _trigramBuckets;
    private readonly uint[] _trigramHashes;
    private readonly byte[] _trigramScores;

    private NgramLanguageModel(
        NgramModelMetadata metadata,
        int[] bigramBuckets,
        uint[] bigramHashes,
        byte[] bigramScores,
        int[] trigramBuckets,
        uint[] trigramHashes,
        byte[] trigramScores)
    {
        Metadata = metadata;
        _bigramBuckets = bigramBuckets;
        _bigramHashes = bigramHashes;
        _bigramScores = bigramScores;
        _trigramBuckets = trigramBuckets;
        _trigramHashes = trigramHashes;
        _trigramScores = trigramScores;
    }

    public NgramModelMetadata Metadata { get; }
    public bool IsEmpty => Metadata.BigramCount == 0 && Metadata.TrigramCount == 0;

    public static NgramLanguageModel Empty(LanguageCode language) =>
        new(
            new NgramModelMetadata(language, 0, 0, NgramFormatConstants.FormatVersion),
            [],
            [],
            [],
            [],
            [],
            []);

    public static Result<NgramLanguageModel> Load(Stream inputStream, LanguageCode? expectedLanguage = null)
    {
        ArgumentNullException.ThrowIfNull(inputStream);

        try
        {
            using var deflateStream = new DeflateStream(inputStream, CompressionMode.Decompress, leaveOpen: true);

            Result<NgramBinaryHeaderV2> headerResult = ValidateHeader(NgramBinaryHeaderV2.ReadFrom(deflateStream), expectedLanguage);
            if (headerResult.IsFailure)
                return headerResult.ToFailure<NgramLanguageModel>();

            NgramBinaryHeaderV2 header = headerResult.Value;
            var reader = new Crc32PayloadReader(deflateStream);

            int[] bigramBuckets = reader.ReadInt32Array(NgramFormatConstants.BucketCount);
            uint[] bigramHashes = reader.ReadUInt32Array(header.BigramCount);
            byte[] bigramScores = reader.ReadBytes(header.BigramCount);

            int[] trigramBuckets = reader.ReadInt32Array(NgramFormatConstants.BucketCount);
            uint[] trigramHashes = reader.ReadUInt32Array(header.TrigramCount);
            byte[] trigramScores = reader.ReadBytes(header.TrigramCount);

            return FinalizeAndValidate(
                header,
                bigramBuckets,
                bigramHashes,
                bigramScores,
                trigramBuckets,
                trigramHashes,
                trigramScores,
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
        catch (IOException ex)
        {
            return EngineErrors.ResourceReadFailed(ArtifactName, ex.Message);
        }
    }

    public static async Task<Result<NgramLanguageModel>> LoadAsync(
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

            byte[] headerBuffer = new byte[NgramFormatConstants.HeaderSizeBytes];
            int headerRead = await deflateStream.ReadAtLeastAsync(
                headerBuffer,
                NgramFormatConstants.HeaderSizeBytes,
                throwOnEndOfStream: false,
                cancellationToken).ConfigureAwait(false);

            HeaderParseOutcome<NgramBinaryHeaderV2> rawOutcome = headerRead < NgramFormatConstants.HeaderSizeBytes
                ? new HeaderParseOutcome<NgramBinaryHeaderV2>(
                    HeaderParseStatus.Truncated,
                    default,
                    DiagnosticMessage: $"Expected {NgramFormatConstants.HeaderSizeBytes}-byte N-gram header, got {headerRead} bytes.")
                : NgramBinaryHeaderV2.ReadFrom(headerBuffer);

            Result<NgramBinaryHeaderV2> headerResult = ValidateHeader(rawOutcome, expectedLanguage);
            if (headerResult.IsFailure)
                return headerResult.ToFailure<NgramLanguageModel>();

            NgramBinaryHeaderV2 header = headerResult.Value;
            var reader = new Crc32PayloadReader(deflateStream);

            int[] bigramBuckets = await reader.ReadInt32ArrayAsync(NgramFormatConstants.BucketCount, cancellationToken).ConfigureAwait(false);
            uint[] bigramHashes = await reader.ReadUInt32ArrayAsync(header.BigramCount, cancellationToken).ConfigureAwait(false);
            byte[] bigramScores = await reader.ReadBytesAsync(header.BigramCount, cancellationToken).ConfigureAwait(false);

            int[] trigramBuckets = await reader.ReadInt32ArrayAsync(NgramFormatConstants.BucketCount, cancellationToken).ConfigureAwait(false);
            uint[] trigramHashes = await reader.ReadUInt32ArrayAsync(header.TrigramCount, cancellationToken).ConfigureAwait(false);
            byte[] trigramScores = await reader.ReadBytesAsync(header.TrigramCount, cancellationToken).ConfigureAwait(false);

            return FinalizeAndValidate(
                header,
                bigramBuckets,
                bigramHashes,
                bigramScores,
                trigramBuckets,
                trigramHashes,
                trigramScores,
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
        catch (IOException ex)
        {
            return EngineErrors.ResourceReadFailed(ArtifactName, ex.Message);
        }
    }

    public byte GetBigramScore(ulong word1Hash, ulong word2Hash)
    {
        if (_bigramHashes.Length == 0)
            return 0;

        ulong hash48 = NgramHasher.HashBigram(word1Hash, word2Hash);
        return LookupScore(hash48, _bigramBuckets, _bigramHashes, _bigramScores);
    }

    public byte GetTrigramScore(ulong word1Hash, ulong word2Hash, ulong word3Hash)
    {
        if (_trigramHashes.Length == 0)
            return 0;

        ulong hash48 = NgramHasher.HashTrigram(word1Hash, word2Hash, word3Hash);
        return LookupScore(hash48, _trigramBuckets, _trigramHashes, _trigramScores);
    }

    private static byte LookupScore(ulong hash48, int[] buckets, uint[] hashes, byte[] scores)
    {
        (int bucket, uint targetHash32) = NgramHasher.SplitFingerprint(hash48);
        int start = buckets[bucket];
        int length = buckets[bucket + 1] - start;

        if (length <= 0)
            return 0;

        int index = Array.BinarySearch(hashes, start, length, targetHash32);
        return index >= 0 ? scores[index] : (byte)0;
    }

    private static Result<NgramBinaryHeaderV2> ValidateHeader(
        HeaderParseOutcome<NgramBinaryHeaderV2> outcome,
        LanguageCode? expectedLanguage)
    {
        if (!outcome.IsSuccess)
        {
            return outcome.Status == HeaderParseStatus.UnsupportedVersion
                ? EngineErrors.UnsupportedBinaryVersion(ArtifactName, outcome.FoundVersion, NgramFormatConstants.FormatVersion)
                : EngineErrors.CorruptedBinary(ArtifactName, outcome.DiagnosticMessage ?? "Invalid N-gram header.");
        }

        Result<LanguageCode> parsedLang = LanguageCode.Parse(outcome.Header.LanguageCode);
        if (parsedLang.IsFailure)
            return EngineErrors.CorruptedBinary(ArtifactName, $"Invalid header language code '{outcome.Header.LanguageCode}'.");

        if (expectedLanguage.HasValue && parsedLang.Value != expectedLanguage.Value)
        {
            return EngineErrors.CorruptedBinary(
                ArtifactName,
                $"Expected N-gram language '{expectedLanguage.Value}', but found '{parsedLang.Value}'.");
        }

        return Result<NgramBinaryHeaderV2>.Ok(outcome.Header);
    }

    private static Result<NgramLanguageModel> FinalizeAndValidate(
        NgramBinaryHeaderV2 header,
        int[] bigramBuckets,
        uint[] bigramHashes,
        byte[] bigramScores,
        int[] trigramBuckets,
        uint[] trigramHashes,
        byte[] trigramScores,
        uint actualCrc)
    {
        if (actualCrc != header.PayloadCrc32)
            return EngineErrors.ChecksumMismatch(ArtifactName, header.PayloadCrc32, actualCrc);

        if (!ValidateBuckets(bigramBuckets, header.BigramCount, "bigram", out string? bucketError) ||
            !ValidateBuckets(trigramBuckets, header.TrigramCount, "trigram", out bucketError))
        {
            return EngineErrors.CorruptedBinary(ArtifactName, bucketError!);
        }

        LanguageCode language = LanguageCode.Parse(header.LanguageCode).Value;
        var metadata = new NgramModelMetadata(language, header.BigramCount, header.TrigramCount, NgramFormatConstants.FormatVersion);

        return Result<NgramLanguageModel>.Ok(new NgramLanguageModel(
            metadata,
            bigramBuckets,
            bigramHashes,
            bigramScores,
            trigramBuckets,
            trigramHashes,
            trigramScores));
    }

    private static bool ValidateBuckets(int[] buckets, int entryCount, string kind, out string? error)
    {
        if (buckets.Length != NgramFormatConstants.BucketCount)
        {
            error = $"Invalid {kind} bucket array length {buckets.Length}.";
            return false;
        }

        if (buckets[0] != 0 || buckets[^1] != entryCount)
        {
            error = $"Invalid {kind} sentinel bucket bounds (start={buckets[0]}, end={buckets[^1]}, expected={entryCount}).";
            return false;
        }

        for (int i = 1; i < buckets.Length; i++)
        {
            if (buckets[i] < buckets[i - 1])
            {
                error = $"Non-monotonic {kind} bucket offset at index {i}: {buckets[i]} < {buckets[i - 1]}.";
                return false;
            }
        }

        error = null;
        return true;
    }
}
