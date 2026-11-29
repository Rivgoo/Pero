using System.Buffers.Binary;
using System.IO.Compression;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Guards;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Formats.Checksums;
using Pero.Formats.Hashing;
using Pero.Formats.Ngrams;
using Pero.Tools.Compiler.Errors;
using Pero.Tools.Compiler.Models;

namespace Pero.Tools.Compiler.Services;

public sealed record NgramReducedArtifact(
    int[] Buckets,
    string HashesTempPath,
    string CountsTempPath,
    int EntryCount,
    uint MaxObservedCount);

public sealed record NgramFinalWriteRequest(
    string FinalPath,
    LanguageCode Language,
    NgramReducedArtifact Bigrams,
    NgramReducedArtifact Trigrams,
    string TempDirectory,
    NgramQuantizationMode QuantizationMode = NgramQuantizationMode.AdaptiveCorpusMax,
    double AssumedMaxLog = NgramFormatConstants.DefaultMaxLogCount,
    double MinAdaptiveMaxLog = 10.0);

public readonly record struct NgramFinalWriteResult(
    uint PayloadCrc32,
    double EffectiveBigramMaxLog,
    double EffectiveTrigramMaxLog);

public readonly record struct NgramMergeProgress(
    long BytesRead,
    long TotalBytes,
    long EntriesProcessed);

/// <summary>
/// Performs bounded fan-in hierarchical k-way merge reduction, single-pass bucket/hash/count output,
/// adaptive logarithmic quantization, and Format v2 compressed <c>.perongram</c> serialization.
/// </summary>
public sealed class NgramCompressor
{
    private const int ChunkIoBufferBytes = 64 * 1024;
    private const int ChunkEntryBytes = sizeof(ulong) + sizeof(int);
    private const int CopyBufferBytes = 131_072;
    private const long ProgressByteStride = 2 * 1024 * 1024;

    public Result<NgramReducedArtifact> MergeToArtifact(
        IReadOnlyList<string> chunkPaths,
        string tempDirectory,
        string prefix,
        int minFrequency,
        int maxOpenStreams = 64,
        IProgress<NgramMergeProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(chunkPaths);
        Guard.NotNullOrWhiteSpace(tempDirectory);
        Guard.NotNullOrWhiteSpace(prefix);
        Guard.Positive(minFrequency);
        Guard.InRange(maxOpenStreams, 4, 512);

        string hashesTempPath = Path.Combine(tempDirectory, $"{prefix}_hashes_{Guid.NewGuid():N}.tmp");
        string countsTempPath = Path.Combine(tempDirectory, $"{prefix}_counts_{Guid.NewGuid():N}.tmp");

        if (chunkPaths.Count == 0)
        {
            int[] emptyBuckets = new int[NgramFormatConstants.BucketCount];
            using (File.Create(hashesTempPath))
            {
            }

            using (File.Create(countsTempPath))
            {
            }

            return Result<NgramReducedArtifact>.Ok(new NgramReducedArtifact(
                emptyBuckets,
                hashesTempPath,
                countsTempPath,
                EntryCount: 0,
                MaxObservedCount: 0));
        }

        var intermediateFiles = new List<string>();
        List<string> activeChunks = [.. chunkPaths];

        try
        {
            long totalMergeWorkBytes = ComputeTotalFileBytes(activeChunks);

            while (activeChunks.Count > maxOpenStreams)
            {
                var nextLevel = new List<string>((activeChunks.Count + maxOpenStreams - 1) / maxOpenStreams);

                for (int offset = 0; offset < activeChunks.Count; offset += maxOpenStreams)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    int batchCount = Math.Min(maxOpenStreams, activeChunks.Count - offset);
                    List<string> batch = activeChunks.GetRange(offset, batchCount);
                    string reducedPath = Path.Combine(tempDirectory, $"{prefix}_l1_{Guid.NewGuid():N}.tmp");
                    intermediateFiles.Add(reducedPath);

                    Result batchResult = MergeIntermediateBatch(batch, reducedPath, cancellationToken);
                    if (batchResult.IsFailure)
                        return batchResult.ToFailure<NgramReducedArtifact>();

                    nextLevel.Add(reducedPath);

                    foreach (string used in batch)
                    {
                        if (intermediateFiles.Contains(used))
                            DeleteFileQuietly(used);
                    }
                }

                activeChunks = nextLevel;
            }

            long finalPassBytes = ComputeTotalFileBytes(activeChunks);
            progress?.Report(new NgramMergeProgress(0, finalPassBytes, 0));

            Result<NgramReducedArtifact> finalResult = MergeFinalPass(
                activeChunks,
                hashesTempPath,
                countsTempPath,
                minFrequency,
                finalPassBytes > 0 ? finalPassBytes : totalMergeWorkBytes,
                progress,
                cancellationToken);

            if (finalResult.IsFailure)
            {
                DeleteFileQuietly(hashesTempPath);
                DeleteFileQuietly(countsTempPath);
            }

            return finalResult;
        }
        finally
        {
            foreach (string tempFile in intermediateFiles)
                DeleteFileQuietly(tempFile);
        }
    }

    public Result<NgramFinalWriteResult> WriteFinalFile(
        NgramFinalWriteRequest request,
        IProgress<(long BytesProcessed, long TotalBytes)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(request);
        Guard.NotNullOrWhiteSpace(request.FinalPath);
        Guard.NotNull(request.Bigrams);
        Guard.NotNull(request.Trigrams);
        Guard.NotNullOrWhiteSpace(request.TempDirectory);

        string payloadTempPath = Path.Combine(request.TempDirectory, $"ngram_payload_{Guid.NewGuid():N}.tmp");

        double bigramMaxLog = ResolveMaxLog(
            request.QuantizationMode,
            request.Bigrams.MaxObservedCount,
            request.AssumedMaxLog,
            request.MinAdaptiveMaxLog);

        double trigramMaxLog = ResolveMaxLog(
            request.QuantizationMode,
            request.Trigrams.MaxObservedCount,
            request.AssumedMaxLog,
            request.MinAdaptiveMaxLog);

        long expectedPayloadBytes =
            ((long)NgramFormatConstants.BucketCount * sizeof(int) * 2L) +
            ((long)request.Bigrams.EntryCount * (sizeof(uint) + sizeof(byte))) +
            ((long)request.Trigrams.EntryCount * (sizeof(uint) + sizeof(byte)));

        long totalProgressUnits = expectedPayloadBytes * 2L;

        try
        {
            uint crc = Crc32.Initialize();
            long bytesStaged = 0;

            using (var payloadStream = new FileStream(
                payloadTempPath,
                FileMode.Create,
                FileAccess.ReadWrite,
                FileShare.None,
                CopyBufferBytes))
            {
                WriteArtifactSection(
                    request.Bigrams,
                    bigramMaxLog,
                    payloadStream,
                    ref crc,
                    delta =>
                    {
                        bytesStaged += delta;
                        progress?.Report((bytesStaged, totalProgressUnits));
                    },
                    cancellationToken);

                WriteArtifactSection(
                    request.Trigrams,
                    trigramMaxLog,
                    payloadStream,
                    ref crc,
                    delta =>
                    {
                        bytesStaged += delta;
                        progress?.Report((bytesStaged, totalProgressUnits));
                    },
                    cancellationToken);

                uint payloadCrc32 = Crc32.Finalize(crc);
                payloadStream.Position = 0;

                string? outputDir = Path.GetDirectoryName(request.FinalPath);
                if (!string.IsNullOrEmpty(outputDir))
                    Directory.CreateDirectory(outputDir);

                using var fileStream = new FileStream(
                    request.FinalPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    CopyBufferBytes);

                using var deflateStream = new DeflateStream(fileStream, CompressionLevel.SmallestSize, leaveOpen: false);

                var header = new NgramBinaryHeaderV2(
                    request.Language.Value,
                    request.Bigrams.EntryCount,
                    request.Trigrams.EntryCount,
                    payloadCrc32);

                header.WriteTo(deflateStream);

                byte[] copyBuffer = new byte[CopyBufferBytes];
                long bytesCompressed = 0;
                int read;

                while ((read = payloadStream.Read(copyBuffer, 0, copyBuffer.Length)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    deflateStream.Write(copyBuffer, 0, read);
                    bytesCompressed += read;
                    progress?.Report((bytesStaged + bytesCompressed, totalProgressUnits));
                }

                return Result<NgramFinalWriteResult>.Ok(new NgramFinalWriteResult(
                    payloadCrc32,
                    bigramMaxLog,
                    trigramMaxLog));
            }
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure("NgramWriteFinal", ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return CompilerErrors.IoFailure("NgramWriteFinal", ex.Message);
        }
        finally
        {
            DeleteFileQuietly(payloadTempPath);
        }
    }

    private static Result MergeIntermediateBatch(
        IReadOnlyList<string> batchPaths,
        string outputChunkPath,
        CancellationToken cancellationToken)
    {
        var streams = new FileStream?[batchPaths.Count];

        try
        {
            var priorityQueue = new PriorityQueue<(ulong Hash, int Count, int ReaderIndex), ulong>();

            for (int i = 0; i < batchPaths.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var fs = OpenSequentialChunk(batchPaths[i]);
                if (TryReadChunkEntry(fs, out ulong hash, out int count))
                {
                    streams[i] = fs;
                    priorityQueue.Enqueue((hash, count, i), hash);
                }
                else
                {
                    fs.Dispose();
                }
            }

            using var outStream = new FileStream(
                outputChunkPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                ChunkIoBufferBytes);

            byte[] outBuffer = new byte[ChunkIoBufferBytes];
            int outBuffered = 0;

            ulong currentHash = 0;
            long currentTotal = 0;
            bool hasCurrent = false;

            while (priorityQueue.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                (ulong hash, int count, int idx) = priorityQueue.Dequeue();

                if (!hasCurrent)
                {
                    currentHash = hash;
                    currentTotal = count;
                    hasCurrent = true;
                }
                else if (hash == currentHash)
                {
                    currentTotal += count;
                }
                else
                {
                    FlushIntermediateEntry(outStream, outBuffer, ref outBuffered, currentHash, currentTotal);
                    currentHash = hash;
                    currentTotal = count;
                }

                FileStream? stream = streams[idx];
                if (stream is not null && TryReadChunkEntry(stream, out ulong nextHash, out int nextCount))
                {
                    priorityQueue.Enqueue((nextHash, nextCount, idx), nextHash);
                }
                else
                {
                    stream?.Dispose();
                    streams[idx] = null;
                }
            }

            if (hasCurrent)
                FlushIntermediateEntry(outStream, outBuffer, ref outBuffered, currentHash, currentTotal);

            if (outBuffered > 0)
                outStream.Write(outBuffer, 0, outBuffered);

            return Result.Ok();
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure("NgramIntermediateMerge", ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return CompilerErrors.IoFailure("NgramIntermediateMerge", ex.Message);
        }
        finally
        {
            foreach (FileStream? stream in streams)
                stream?.Dispose();
        }
    }

    private static Result<NgramReducedArtifact> MergeFinalPass(
        IReadOnlyList<string> chunkPaths,
        string hashesTempPath,
        string countsTempPath,
        int minFrequency,
        long totalBytes,
        IProgress<NgramMergeProgress>? progress,
        CancellationToken cancellationToken)
    {
        var streams = new FileStream?[chunkPaths.Count];

        try
        {
            var priorityQueue = new PriorityQueue<(ulong Hash, int Count, int ReaderIndex), ulong>();

            for (int i = 0; i < chunkPaths.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var fs = OpenSequentialChunk(chunkPaths[i]);
                if (TryReadChunkEntry(fs, out ulong hash, out int count))
                {
                    streams[i] = fs;
                    priorityQueue.Enqueue((hash, count, i), hash);
                }
                else
                {
                    fs.Dispose();
                }
            }

            int[] buckets = new int[NgramFormatConstants.BucketCount];
            int currentBucket = 0;
            buckets[0] = 0;

            using var hashesStream = new FileStream(hashesTempPath, FileMode.Create, FileAccess.Write, FileShare.None, ChunkIoBufferBytes);
            using var countsStream = new FileStream(countsTempPath, FileMode.Create, FileAccess.Write, FileShare.None, ChunkIoBufferBytes);

            byte[] hashWriteBuffer = new byte[ChunkIoBufferBytes];
            byte[] countWriteBuffer = new byte[ChunkIoBufferBytes];
            int hashBuffered = 0;
            int countBuffered = 0;

            ulong currentHash = 0;
            long currentTotal = 0;
            bool hasCurrent = false;
            int survivingCount = 0;
            uint maxObservedCount = 0;
            long bytesConsumed = 0;
            long nextProgressBytes = ProgressByteStride;
            long entriesRead = 0;

            while (priorityQueue.Count > 0)
            {
                if ((++entriesRead & 0xFFFF) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                (ulong hash, int count, int idx) = priorityQueue.Dequeue();
                bytesConsumed += ChunkEntryBytes;

                if (!hasCurrent)
                {
                    currentHash = hash;
                    currentTotal = count;
                    hasCurrent = true;
                }
                else if (hash == currentHash)
                {
                    currentTotal += count;
                }
                else
                {
                    if (currentTotal >= minFrequency)
                    {
                        EmitSurvivingEntry(
                            currentHash,
                            currentTotal,
                            buckets,
                            ref currentBucket,
                            ref survivingCount,
                            ref maxObservedCount,
                            hashesStream,
                            hashWriteBuffer,
                            ref hashBuffered,
                            countsStream,
                            countWriteBuffer,
                            ref countBuffered);
                    }

                    currentHash = hash;
                    currentTotal = count;
                }

                FileStream? stream = streams[idx];
                if (stream is not null && TryReadChunkEntry(stream, out ulong nextHash, out int nextCount))
                {
                    priorityQueue.Enqueue((nextHash, nextCount, idx), nextHash);
                }
                else
                {
                    stream?.Dispose();
                    streams[idx] = null;
                }

                if (progress is not null && bytesConsumed >= nextProgressBytes)
                {
                    progress.Report(new NgramMergeProgress(bytesConsumed, totalBytes, entriesRead));
                    nextProgressBytes = bytesConsumed + ProgressByteStride;
                }
            }

            if (hasCurrent && currentTotal >= minFrequency)
            {
                EmitSurvivingEntry(
                    currentHash,
                    currentTotal,
                    buckets,
                    ref currentBucket,
                    ref survivingCount,
                    ref maxObservedCount,
                    hashesStream,
                    hashWriteBuffer,
                    ref hashBuffered,
                    countsStream,
                    countWriteBuffer,
                    ref countBuffered);
            }

            if (hashBuffered > 0)
                hashesStream.Write(hashWriteBuffer, 0, hashBuffered);

            if (countBuffered > 0)
                countsStream.Write(countWriteBuffer, 0, countBuffered);

            while (currentBucket < NgramFormatConstants.BucketCount - 1)
            {
                currentBucket++;
                buckets[currentBucket] = survivingCount;
            }

            progress?.Report(new NgramMergeProgress(totalBytes, totalBytes, entriesRead));

            return Result<NgramReducedArtifact>.Ok(new NgramReducedArtifact(
                buckets,
                hashesTempPath,
                countsTempPath,
                survivingCount,
                maxObservedCount));
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure("NgramFinalMerge", ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return CompilerErrors.IoFailure("NgramFinalMerge", ex.Message);
        }
        finally
        {
            foreach (FileStream? stream in streams)
                stream?.Dispose();
        }
    }

    private static void EmitSurvivingEntry(
        ulong hash48,
        long totalCount,
        int[] buckets,
        ref int currentBucket,
        ref int survivingCount,
        ref uint maxObservedCount,
        FileStream hashesStream,
        byte[] hashBuffer,
        ref int hashBuffered,
        FileStream countsStream,
        byte[] countBuffer,
        ref int countBuffered)
    {
        (int bucket, uint suffix32) = NgramHasher.SplitFingerprint(hash48);

        while (currentBucket < bucket)
        {
            currentBucket++;
            buckets[currentBucket] = survivingCount;
        }

        uint clampedCount = totalCount >= uint.MaxValue ? uint.MaxValue : (uint)totalCount;
        if (clampedCount > maxObservedCount)
            maxObservedCount = clampedCount;

        BinaryPrimitives.WriteUInt32LittleEndian(hashBuffer.AsSpan(hashBuffered, 4), suffix32);
        hashBuffered += 4;
        if (hashBuffered == hashBuffer.Length)
        {
            hashesStream.Write(hashBuffer, 0, hashBuffered);
            hashBuffered = 0;
        }

        BinaryPrimitives.WriteUInt32LittleEndian(countBuffer.AsSpan(countBuffered, 4), clampedCount);
        countBuffered += 4;
        if (countBuffered == countBuffer.Length)
        {
            countsStream.Write(countBuffer, 0, countBuffered);
            countBuffered = 0;
        }

        survivingCount++;
    }

    private static void WriteArtifactSection(
        NgramReducedArtifact artifact,
        double maxLog,
        Stream payloadStream,
        ref uint crc,
        Action<long> onBytesWritten,
        CancellationToken cancellationToken)
    {
        byte[] bucketBytes = new byte[artifact.Buckets.Length * sizeof(int)];
        for (int i = 0; i < artifact.Buckets.Length; i++)
            BinaryPrimitives.WriteInt32LittleEndian(bucketBytes.AsSpan(i * sizeof(int), sizeof(int)), artifact.Buckets[i]);

        WriteAndUpdateCrc(payloadStream, bucketBytes, ref crc);
        onBytesWritten(bucketBytes.Length);

        if (artifact.EntryCount == 0)
            return;

        byte[] copyBuffer = new byte[CopyBufferBytes];
        using (var hashReader = new FileStream(
            artifact.HashesTempPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            CopyBufferBytes,
            FileOptions.SequentialScan))
        {
            int read;
            while ((read = hashReader.Read(copyBuffer, 0, copyBuffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteAndUpdateCrc(payloadStream, copyBuffer.AsSpan(0, read), ref crc);
                onBytesWritten(read);
            }
        }

        byte[] scoreBuffer = new byte[CopyBufferBytes / 4];
        using var countReader = new FileStream(
            artifact.CountsTempPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            CopyBufferBytes,
            FileOptions.SequentialScan);

        int countBytesRead;
        while ((countBytesRead = ReadAlignedCountBytes(countReader, copyBuffer)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int entries = countBytesRead / sizeof(uint);
            for (int i = 0; i < entries; i++)
            {
                uint rawCount = BinaryPrimitives.ReadUInt32LittleEndian(copyBuffer.AsSpan(i * sizeof(uint), sizeof(uint)));
                double logCurrent = Math.Log(rawCount + 1d);
                double scaled = Math.Clamp((logCurrent / maxLog) * 255d, 1d, 255d);
                scoreBuffer[i] = (byte)Math.Round(scaled);
            }

            WriteAndUpdateCrc(payloadStream, scoreBuffer.AsSpan(0, entries), ref crc);
            onBytesWritten(entries);
        }
    }

    private static int ReadAlignedCountBytes(FileStream stream, byte[] buffer)
    {
        int totalRead = stream.Read(buffer, 0, buffer.Length);
        if (totalRead == 0)
            return 0;

        int remainder = totalRead % sizeof(uint);
        if (remainder != 0)
        {
            int missing = sizeof(uint) - remainder;
            stream.ReadExactly(buffer.AsSpan(totalRead, missing));
            totalRead += missing;
        }

        return totalRead;
    }

    private static FileStream OpenSequentialChunk(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, ChunkIoBufferBytes, FileOptions.SequentialScan);

    private static void FlushIntermediateEntry(
        FileStream outStream,
        byte[] buffer,
        ref int buffered,
        ulong hash,
        long totalCount)
    {
        int clamped = totalCount >= int.MaxValue ? int.MaxValue : (int)totalCount;

        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(buffered, 8), hash);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(buffered + 8, 4), clamped);
        buffered += ChunkEntryBytes;

        if (buffered + ChunkEntryBytes > buffer.Length)
        {
            outStream.Write(buffer, 0, buffered);
            buffered = 0;
        }
    }

    private static bool TryReadChunkEntry(Stream stream, out ulong hash, out int count)
    {
        Span<byte> buffer = stackalloc byte[ChunkEntryBytes];
        int bytesRead = stream.ReadAtLeast(buffer, ChunkEntryBytes, throwOnEndOfStream: false);
        if (bytesRead < ChunkEntryBytes)
        {
            hash = 0;
            count = 0;
            return false;
        }

        hash = BinaryPrimitives.ReadUInt64LittleEndian(buffer[..8]);
        count = BinaryPrimitives.ReadInt32LittleEndian(buffer.Slice(8, 4));
        return true;
    }

    private static double ResolveMaxLog(
        NgramQuantizationMode mode,
        uint maxObservedCount,
        double fixedAssumedMaxLog,
        double minAdaptiveMaxLog)
    {
        if (mode == NgramQuantizationMode.FixedAssumedMaxLog)
            return fixedAssumedMaxLog;

        double observedLog = maxObservedCount > 0
            ? Math.Log(maxObservedCount + 1d)
            : minAdaptiveMaxLog;

        return Math.Max(observedLog, minAdaptiveMaxLog);
    }

    private static long ComputeTotalFileBytes(IReadOnlyList<string> paths)
    {
        long total = 0;
        for (int i = 0; i < paths.Count; i++)
        {
            var info = new FileInfo(paths[i]);
            if (info.Exists)
                total += info.Length;
        }

        return total;
    }

    private static void WriteAndUpdateCrc(Stream target, ReadOnlySpan<byte> data, ref uint crc)
    {
        target.Write(data);
        crc = Crc32.Update(crc, data);
    }

    private static void DeleteFileQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
