using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Guards;
using Pero.Core.Common.Results;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Core.Observability;
using Pero.Tools.Compiler.Contracts;
using Pero.Tools.Compiler.Errors;
using Pero.Tools.Compiler.Models;

namespace Pero.Tools.Compiler.Services;

/// <summary>
/// Orchestrates lock-free thread-local corpus N-gram counting, deterministic entry-capped spilling,
/// hierarchical k-way reduction, and Format v2 <c>.perongram</c> serialization with byte-accurate progress telemetry.
/// </summary>
public sealed class NgramBuilderFacade
{
    private const int SpillBufferBytes = 64 * 1024;
    private const int ChunkEntryBytes = sizeof(ulong) + sizeof(int);
    private const long ProgressThrottleMs = 200;

    private readonly NgramCounter _counter;
    private readonly NgramCompressor _compressor;
    private readonly IPeroLogger _logger;

    public NgramBuilderFacade(
        NgramCounter counter,
        NgramCompressor compressor,
        IPeroLogger? logger = null)
    {
        Guard.NotNull(counter);
        Guard.NotNull(compressor);

        _counter = counter;
        _compressor = compressor;
        _logger = logger ?? NullPeroLogger.Instance;
    }

    public Result<NgramBuildStatistics> Build<TTag>(
        IReadOnlyList<string> corpusFiles,
        IMorphologicalLexicon<TTag> lexicon,
        NgramBuildOptions options,
        IProgress<NgramBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
        where TTag : MorphologicalTag
    {
        Guard.NotNull(lexicon);
        return Build(corpusFiles, word => lexicon.Contains(word), options, progress, cancellationToken);
    }

    public Result<NgramBuildStatistics> Build(
        IReadOnlyList<string> corpusFiles,
        WordMembershipPredicate isKnownWord,
        NgramBuildOptions options,
        IProgress<NgramBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(corpusFiles);
        Guard.NotNull(isKnownWord);
        Guard.NotNull(options);

        Result validation = options.Validate();
        if (validation.IsFailure)
            return validation.ToFailure<NgramBuildStatistics>();

        if (corpusFiles.Count == 0)
            return CompilerErrors.EmptyCorpus();

        string tempDir = string.IsNullOrWhiteSpace(options.TempDirectory)
            ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(options.OutputPath))!, ".ngram_cache")
            : options.TempDirectory;

        var bigramChunkPaths = new ConcurrentBag<string>();
        var trigramChunkPaths = new ConcurrentBag<string>();
        NgramReducedArtifact? bigramArtifact = null;
        NgramReducedArtifact? trigramArtifact = null;

        var stopwatch = Stopwatch.StartNew();

        try
        {
            Directory.CreateDirectory(tempDir);

            long totalCorpusBytes = ComputeCorpusTotalBytes(corpusFiles);
            int perThreadEntryBudget = ComputePerThreadEntryBudget(
                options.MaxMemoryUsageBytes,
                options.MaxDegreeOfParallelism);

            var counterOptions = new NgramCounterOptions(
                options.EffectiveCulture,
                options.NormalizeApostrophes,
                options.BoundaryMode);

            int processedFiles = 0;
            int spilledChunks = 0;
            long processedBytes = 0;
            long totalValidTokens = 0;
            long lastReportTickMs = Environment.TickCount64 - ProgressThrottleMs;
            Error? workerError = null;

            ReportCorpusProgress(progress, 0, corpusFiles.Count, 0, totalCorpusBytes, 0, 0);

            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = options.MaxDegreeOfParallelism,
                CancellationToken = cancellationToken
            };

            Parallel.ForEach(
                corpusFiles,
                parallelOptions,
                () => new WorkerAccumulator(perThreadEntryBudget),
                (file, loopState, worker) =>
                {
                    if (Volatile.Read(ref workerError) is not null)
                    {
                        loopState.Stop();
                        return worker;
                    }

                    Result<NgramFileCountResult> fileResult = _counter.ProcessFileDetailed(
                        file,
                        isKnownWord,
                        worker.Bigrams,
                        worker.Trigrams,
                        counterOptions,
                        deltaBytes =>
                        {
                            long totalRead = Interlocked.Add(ref processedBytes, deltaBytes);
                            if (progress is not null && TryAcquireReportSlot(ref lastReportTickMs))
                            {
                                ReportCorpusProgress(
                                    progress,
                                    Volatile.Read(ref processedFiles),
                                    corpusFiles.Count,
                                    Math.Min(totalRead, totalCorpusBytes),
                                    totalCorpusBytes,
                                    Volatile.Read(ref totalValidTokens),
                                    Volatile.Read(ref spilledChunks));
                            }
                        },
                        cancellationToken);

                    if (fileResult.IsFailure)
                    {
                        Interlocked.CompareExchange(ref workerError, fileResult.Error, null);
                        loopState.Stop();
                        return worker;
                    }

                    Interlocked.Add(ref totalValidTokens, fileResult.Value.ValidTokens);

                    if (worker.TotalEntries >= perThreadEntryBudget)
                    {
                        SpillWorkerAccumulator(
                            worker,
                            tempDir,
                            bigramChunkPaths,
                            trigramChunkPaths,
                            ref spilledChunks,
                            cancellationToken);
                    }

                    int currentFiles = Interlocked.Increment(ref processedFiles);
                    if (progress is not null &&
                        (currentFiles == corpusFiles.Count || TryAcquireReportSlot(ref lastReportTickMs)))
                    {
                        ReportCorpusProgress(
                            progress,
                            currentFiles,
                            corpusFiles.Count,
                            Math.Min(Volatile.Read(ref processedBytes), totalCorpusBytes),
                            totalCorpusBytes,
                            Volatile.Read(ref totalValidTokens),
                            Volatile.Read(ref spilledChunks));
                    }

                    return worker;
                },
                worker =>
                {
                    if (Volatile.Read(ref workerError) is not null)
                    {
                        worker.Clear();
                        return;
                    }

                    if (worker.TotalEntries > 0)
                    {
                        SpillWorkerAccumulator(
                            worker,
                            tempDir,
                            bigramChunkPaths,
                            trigramChunkPaths,
                            ref spilledChunks,
                            cancellationToken);
                    }
                });

            if (workerError is not null)
                return Result<NgramBuildStatistics>.Bad(workerError);

            ReportCorpusProgress(
                progress,
                corpusFiles.Count,
                corpusFiles.Count,
                totalCorpusBytes,
                totalCorpusBytes,
                totalValidTokens,
                spilledChunks);

            var bigramMergeProgress = progress is null
                ? null
                : new Progress<NgramMergeProgress>(p => progress.Report(new NgramBuildProgress(
                    NgramBuildPhase.MergingBigrams,
                    corpusFiles.Count,
                    corpusFiles.Count,
                    p.BytesRead,
                    p.TotalBytes,
                    p.EntriesProcessed,
                    0,
                    totalValidTokens,
                    spilledChunks,
                    GC.GetTotalMemory(forceFullCollection: false))));

            Result<NgramReducedArtifact> biMergeResult = _compressor.MergeToArtifact(
                [.. bigramChunkPaths],
                tempDir,
                "bi",
                options.MinBigramFrequency,
                options.MaxOpenMergeStreams,
                bigramMergeProgress,
                cancellationToken);

            DeleteFilesQuietly(bigramChunkPaths);

            if (biMergeResult.IsFailure)
                return biMergeResult.ToFailure<NgramBuildStatistics>();

            bigramArtifact = biMergeResult.Value;

            var trigramMergeProgress = progress is null
                ? null
                : new Progress<NgramMergeProgress>(p => progress.Report(new NgramBuildProgress(
                    NgramBuildPhase.MergingTrigrams,
                    corpusFiles.Count,
                    corpusFiles.Count,
                    p.BytesRead,
                    p.TotalBytes,
                    p.EntriesProcessed,
                    0,
                    totalValidTokens,
                    spilledChunks,
                    GC.GetTotalMemory(forceFullCollection: false))));

            Result<NgramReducedArtifact> triMergeResult = _compressor.MergeToArtifact(
                [.. trigramChunkPaths],
                tempDir,
                "tri",
                options.MinTrigramFrequency,
                options.MaxOpenMergeStreams,
                trigramMergeProgress,
                cancellationToken);

            DeleteFilesQuietly(trigramChunkPaths);

            if (triMergeResult.IsFailure)
                return triMergeResult.ToFailure<NgramBuildStatistics>();

            trigramArtifact = triMergeResult.Value;

            var writeProgress = progress is null
                ? null
                : new Progress<(long BytesProcessed, long TotalBytes)>(p => progress.Report(new NgramBuildProgress(
                    NgramBuildPhase.WritingBinary,
                    corpusFiles.Count,
                    corpusFiles.Count,
                    p.BytesProcessed,
                    p.TotalBytes,
                    0,
                    (long)bigramArtifact.EntryCount + trigramArtifact.EntryCount,
                    totalValidTokens,
                    spilledChunks,
                    GC.GetTotalMemory(forceFullCollection: false))));

            var writeRequest = new NgramFinalWriteRequest(
                options.OutputPath,
                options.Language,
                bigramArtifact,
                trigramArtifact,
                tempDir,
                options.QuantizationMode,
                options.AssumedMaxLog,
                options.MinAdaptiveMaxLog);

            Result<NgramFinalWriteResult> writeResult = _compressor.WriteFinalFile(
                writeRequest,
                writeProgress,
                cancellationToken);

            if (writeResult.IsFailure)
                return writeResult.ToFailure<NgramBuildStatistics>();

            stopwatch.Stop();

            progress?.Report(new NgramBuildProgress(
                NgramBuildPhase.Completed,
                corpusFiles.Count,
                corpusFiles.Count,
                totalCorpusBytes,
                totalCorpusBytes,
                (long)bigramArtifact.EntryCount + trigramArtifact.EntryCount,
                (long)bigramArtifact.EntryCount + trigramArtifact.EntryCount,
                totalValidTokens,
                spilledChunks,
                GC.GetTotalMemory(forceFullCollection: false)));

            NgramFinalWriteResult writeStats = writeResult.Value;

            return Result<NgramBuildStatistics>.Ok(new NgramBuildStatistics(
                options.Language,
                options.OutputPath,
                processedFiles,
                totalValidTokens,
                bigramArtifact.EntryCount,
                trigramArtifact.EntryCount,
                spilledChunks,
                writeStats.PayloadCrc32,
                bigramArtifact.MaxObservedCount,
                trigramArtifact.MaxObservedCount,
                writeStats.EffectiveBigramMaxLog,
                writeStats.EffectiveTrigramMaxLog,
                stopwatch.Elapsed));
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure("NgramBuild", ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return CompilerErrors.IoFailure("NgramBuild", ex.Message);
        }
        finally
        {
            DeleteFilesQuietly(bigramChunkPaths);
            DeleteFilesQuietly(trigramChunkPaths);

            if (bigramArtifact is not null)
            {
                DeleteFileQuietly(bigramArtifact.HashesTempPath);
                DeleteFileQuietly(bigramArtifact.CountsTempPath);
            }

            if (trigramArtifact is not null)
            {
                DeleteFileQuietly(trigramArtifact.HashesTempPath);
                DeleteFileQuietly(trigramArtifact.CountsTempPath);
            }
        }
    }

    private void SpillWorkerAccumulator(
        WorkerAccumulator worker,
        string tempDir,
        ConcurrentBag<string> bigramChunkPaths,
        ConcurrentBag<string> trigramChunkPaths,
        ref int spilledChunks,
        CancellationToken cancellationToken)
    {
        if (worker.Bigrams.Count > 0)
            bigramChunkPaths.Add(DumpChunk(worker.Bigrams, tempDir, "bi", cancellationToken));

        if (worker.Trigrams.Count > 0)
            trigramChunkPaths.Add(DumpChunk(worker.Trigrams, tempDir, "tri", cancellationToken));

        worker.Clear();

        int spillIdx = Interlocked.Increment(ref spilledChunks);
        _logger.Log(
            PeroLogLevel.Information,
            nameof(NgramBuilderFacade),
            "Ngram.SpillChunk",
            $"Worker spilled thread-local N-gram chunk #{spillIdx}.");
    }

    private static string DumpChunk(
        Dictionary<ulong, int> data,
        string tempDir,
        string prefix,
        CancellationToken cancellationToken)
    {
        string path = Path.Combine(tempDir, $"{prefix}_{Guid.NewGuid():N}.tmp");

        ulong[] sortedKeys = [.. data.Keys];
        Array.Sort(sortedKeys);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, SpillBufferBytes);
        byte[] buffer = new byte[SpillBufferBytes];
        int buffered = 0;

        for (int i = 0; i < sortedKeys.Length; i++)
        {
            if ((i & 0xFFFF) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            ulong key = sortedKeys[i];
            int count = data[key];

            BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(buffered, 8), key);
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(buffered + 8, 4), count);
            buffered += ChunkEntryBytes;

            if (buffered + ChunkEntryBytes > buffer.Length)
            {
                fs.Write(buffer, 0, buffered);
                buffered = 0;
            }
        }

        if (buffered > 0)
            fs.Write(buffer, 0, buffered);

        return path;
    }

    private static int ComputePerThreadEntryBudget(long maxMemoryBytes, int degreeOfParallelism)
    {
        long usableBytes = Math.Max(64L * 1024 * 1024, (long)(maxMemoryBytes * 0.70d));
        long rawPerThread = usableBytes / (Math.Max(1, degreeOfParallelism) * 40L);
        return (int)Math.Clamp(rawPerThread, 150_000L, 4_000_000L);
    }

    private static long ComputeCorpusTotalBytes(IReadOnlyList<string> corpusFiles)
    {
        long total = 0;
        for (int i = 0; i < corpusFiles.Count; i++)
        {
            var info = new FileInfo(corpusFiles[i]);
            if (info.Exists)
                total += info.Length;
        }

        return total;
    }

    private static bool TryAcquireReportSlot(ref long lastReportTickMs)
    {
        long now = Environment.TickCount64;
        long prev = Volatile.Read(ref lastReportTickMs);
        if (now - prev < ProgressThrottleMs)
            return false;

        return Interlocked.CompareExchange(ref lastReportTickMs, now, prev) == prev;
    }

    private static void ReportCorpusProgress(
        IProgress<NgramBuildProgress>? progress,
        int processedFiles,
        int totalFiles,
        long processedBytes,
        long totalBytes,
        long validTokens,
        int spilledChunks)
    {
        if (progress is null)
            return;

        progress.Report(new NgramBuildProgress(
            NgramBuildPhase.CountingCorpus,
            processedFiles,
            totalFiles,
            processedBytes,
            totalBytes,
            0,
            0,
            validTokens,
            spilledChunks,
            GC.GetTotalMemory(forceFullCollection: false)));
    }

    private static void DeleteFilesQuietly(IEnumerable<string> paths)
    {
        foreach (string path in paths)
            DeleteFileQuietly(path);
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

    private sealed class WorkerAccumulator(int budget)
    {
        private readonly int _initialCap = (int)Math.Clamp(budget / 8, 8_192, 262_144);

        public Dictionary<ulong, int> Bigrams { get; } = new((int)Math.Clamp(budget / 8, 8_192, 262_144));
        public Dictionary<ulong, int> Trigrams { get; } = new((int)Math.Clamp(budget / 8, 8_192, 262_144));

        public int TotalEntries => Bigrams.Count + Trigrams.Count;

        public void Clear()
        {
            Bigrams.Clear();
            Trigrams.Clear();

            if (Bigrams.Capacity > _initialCap * 4)
                Bigrams.TrimExcess(_initialCap);

            if (Trigrams.Capacity > _initialCap * 4)
                Trigrams.TrimExcess(_initialCap);
        }
    }
}
