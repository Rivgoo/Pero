using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Tools.Compiler.Errors;

namespace Pero.Languages.Uk_UA.Tools.Console.Services;

/// <summary>
/// Parallel corpus frequency counter supporting zero-allocation dictionary whitelisting,
/// <see cref="Dictionary{TKey, TValue}.AlternateLookup{TAlternateKey}"/> token increments, and byte-level progress tracking.
/// </summary>
public sealed class CorpusAnalyzer
{
    private const int StreamBufferSizeBytes = 1024 * 1024;
    private const int MaxWordBufferLength = 256;
    private const int CancellationCheckIntervalLines = 4096;
    private const long ProgressReportDeltaBytes = 512 * 1024;
    private const long ProgressThrottleMs = 200;

    public Result<IReadOnlyDictionary<string, long>> Analyze(
        IReadOnlyList<string> filePaths,
        IReadOnlySet<string>? allowedWords = null,
        bool normalizeApostrophes = true,
        int maxDegreeOfParallelism = 0,
        IProgress<CorpusProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filePaths);

        if (filePaths.Count == 0)
            return CompilerErrors.EmptyCorpus();

        int effectiveParallelism = maxDegreeOfParallelism > 0
            ? maxDegreeOfParallelism
            : Environment.ProcessorCount;

        long totalBytes = ComputeTotalBytes(filePaths);
        long processedBytes = 0;
        long lastReportTickMs = Environment.TickCount64 - ProgressThrottleMs;
        int processedFiles = 0;

        var globalCounts = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        Error? workerError = null;

        progress?.Report(new CorpusProgress(0, filePaths.Count, 0, totalBytes, GC.GetTotalMemory(false)));

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = effectiveParallelism,
            CancellationToken = cancellationToken
        };

        try
        {
            Parallel.ForEach(
                filePaths,
                parallelOptions,
                () => new Dictionary<string, long>(32_768, StringComparer.OrdinalIgnoreCase),
                (file, loopState, localCounts) =>
                {
                    if (Volatile.Read(ref workerError) is not null)
                    {
                        loopState.Stop();
                        return localCounts;
                    }

                    Result<long> fileResult = CountFile(
                        file,
                        localCounts,
                        allowedWords,
                        normalizeApostrophes,
                        deltaBytes =>
                        {
                            long totalRead = Interlocked.Add(ref processedBytes, deltaBytes);
                            if (progress is not null && TryAcquireSlot(ref lastReportTickMs))
                            {
                                progress.Report(new CorpusProgress(
                                    Volatile.Read(ref processedFiles),
                                    filePaths.Count,
                                    Math.Min(totalRead, totalBytes),
                                    totalBytes,
                                    GC.GetTotalMemory(forceFullCollection: false)));
                            }
                        },
                        cancellationToken);

                    if (fileResult.IsFailure)
                    {
                        Interlocked.CompareExchange(ref workerError, fileResult.Error, null);
                        loopState.Stop();
                        return localCounts;
                    }

                    int current = Interlocked.Increment(ref processedFiles);
                    if (progress is not null && (current == filePaths.Count || TryAcquireSlot(ref lastReportTickMs)))
                    {
                        progress.Report(new CorpusProgress(
                            current,
                            filePaths.Count,
                            Math.Min(Volatile.Read(ref processedBytes), totalBytes),
                            totalBytes,
                            GC.GetTotalMemory(forceFullCollection: false)));
                    }

                    return localCounts;
                },
                localCounts =>
                {
                    foreach ((string word, long count) in localCounts)
                    {
                        globalCounts.AddOrUpdate(
                            word,
                            static (_, delta) => delta,
                            static (_, existingValue, delta) => existingValue + delta,
                            count);
                    }
                });
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }

        if (workerError is not null)
            return Result<IReadOnlyDictionary<string, long>>.Bad(workerError);

        progress?.Report(new CorpusProgress(
            filePaths.Count,
            filePaths.Count,
            totalBytes,
            totalBytes,
            GC.GetTotalMemory(forceFullCollection: false)));

        return Result<IReadOnlyDictionary<string, long>>.Ok(globalCounts);
    }

    private static Result<long> CountFile(
        string filePath,
        Dictionary<string, long> localCounts,
        IReadOnlySet<string>? allowedWords,
        bool normalizeApostrophes,
        Action<long>? onBytesDelta,
        CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                StreamBufferSizeBytes,
                FileOptions.SequentialScan);
            using var reader = new StreamReader(stream);

            long totalLength = stream.Length;
            long lastReported = 0;

            Dictionary<string, long>.AlternateLookup<ReadOnlySpan<char>> localLookup =
                localCounts.GetAlternateLookup<ReadOnlySpan<char>>();

            HashSet<string>? allowedHashSet = allowedWords as HashSet<string>;
            bool hasAllowedLookup = allowedHashSet is not null;
            HashSet<string>.AlternateLookup<ReadOnlySpan<char>> allowedLookup = hasAllowedLookup
                ? allowedHashSet!.GetAlternateLookup<ReadOnlySpan<char>>()
                : default;

            int lineNo = 0;
            string? line;

            while ((line = reader.ReadLine()) is not null)
            {
                if ((++lineNo & (CancellationCheckIntervalLines - 1)) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (onBytesDelta is not null)
                    {
                        long pos = stream.Position;
                        long delta = pos - lastReported;
                        if (delta >= ProgressReportDeltaBytes)
                        {
                            onBytesDelta(delta);
                            lastReported = pos;
                        }
                    }
                }

                ParseLineAndCount(
                    line.AsSpan(),
                    localLookup,
                    allowedWords,
                    hasAllowedLookup,
                    allowedLookup,
                    normalizeApostrophes,
                    UkrainianLexer.UkCulture);
            }

            if (onBytesDelta is not null && totalLength > lastReported)
                onBytesDelta(totalLength - lastReported);

            return Result<long>.Ok(totalLength);
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure(filePath, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return CompilerErrors.IoFailure(filePath, ex.Message);
        }
    }

    private static void ParseLineAndCount(
        ReadOnlySpan<char> line,
        Dictionary<string, long>.AlternateLookup<ReadOnlySpan<char>> localLookup,
        IReadOnlySet<string>? allowedWords,
        bool hasAllowedLookup,
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> allowedLookup,
        bool normalizeApostrophes,
        CultureInfo culture)
    {
        Span<char> wordBuffer = stackalloc char[MaxWordBufferLength];
        int length = 0;

        for (int i = 0; i <= line.Length; i++)
        {
            bool isWordChar = false;
            char current = '\0';

            if (i < line.Length)
            {
                current = line[i];
                isWordChar = char.IsLetter(current) || IsApostrophe(current) || current == '-';
            }

            if (isWordChar)
            {
                if (length < MaxWordBufferLength)
                {
                    char normalized = normalizeApostrophes && current is '’' or 'ʼ'
                        ? '\''
                        : char.ToLower(current, culture);

                    wordBuffer[length++] = normalized;
                }

                continue;
            }

            if (length > 0)
            {
                ReadOnlySpan<char> trimmed = TrimBoundaryJoiners(wordBuffer[..length]);
                if (!trimmed.IsEmpty && IsAllowedWord(trimmed, allowedWords, hasAllowedLookup, allowedLookup))
                {
                    if (localLookup.TryGetValue(trimmed, out long existing))
                    {
                        localLookup[trimmed] = existing + 1;
                    }
                    else
                    {
                        string materialized = trimmed.ToString();
                        localLookup[materialized.AsSpan()] = 1;
                    }
                }

                length = 0;
            }
        }
    }

    private static bool IsAllowedWord(
        ReadOnlySpan<char> trimmed,
        IReadOnlySet<string>? allowedWords,
        bool hasAllowedLookup,
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> allowedLookup)
    {
        if (allowedWords is null)
            return true;

        return hasAllowedLookup
            ? allowedLookup.Contains(trimmed)
            : allowedWords.Contains(trimmed.ToString());
    }

    private static long ComputeTotalBytes(IReadOnlyList<string> paths)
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

    private static bool TryAcquireSlot(ref long lastReportTickMs)
    {
        long now = Environment.TickCount64;
        long prev = Volatile.Read(ref lastReportTickMs);
        if (now - prev < ProgressThrottleMs)
            return false;

        return Interlocked.CompareExchange(ref lastReportTickMs, now, prev) == prev;
    }

    private static ReadOnlySpan<char> TrimBoundaryJoiners(ReadOnlySpan<char> span)
    {
        int start = 0;
        int end = span.Length - 1;

        while (start <= end && IsBoundaryJoiner(span[start]))
            start++;

        while (end >= start && IsBoundaryJoiner(span[end]))
            end--;

        return start > end ? [] : span[start..(end + 1)];
    }

    private static bool IsBoundaryJoiner(char c) => IsApostrophe(c) || c == '-';
    private static bool IsApostrophe(char c) => c is '\'' or '’' or 'ʼ';
}
