using System.Globalization;
using System.Runtime.InteropServices;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Guards;
using Pero.Core.Common.Results;
using Pero.Formats.Hashing;
using Pero.Tools.Compiler.Contracts;
using Pero.Tools.Compiler.Errors;
using Pero.Tools.Compiler.Models;

namespace Pero.Tools.Compiler.Services;

public sealed record NgramCounterOptions(
    CultureInfo? NormalizationCulture = null,
    bool NormalizeApostrophes = true,
    NgramBoundaryMode BoundaryMode = NgramBoundaryMode.StrictWordContiguous)
{
    public CultureInfo EffectiveCulture =>
        NormalizationCulture ?? CultureInfo.InvariantCulture;
}

public readonly record struct NgramFileCountResult(long ValidTokens, long BytesProcessed);

/// <summary>
/// Harvests dictionary-verified bigram and trigram counts from corpus files using canonical
/// <see cref="NgramHasher"/> 64-bit mixing and strict boundary flushing across punctuation/digits.
/// </summary>
public sealed class NgramCounter
{
    private const int StreamBufferSizeBytes = 1024 * 1024;
    private const int MaxWordBufferLength = 256;
    private const int CancellationCheckIntervalLines = 4096;
    private const long ProgressReportDeltaBytes = 512 * 1024;

    public Result<long> ProcessFile(
        string path,
        WordMembershipPredicate isKnownWord,
        Dictionary<ulong, int> bigrams,
        Dictionary<ulong, int> trigrams,
        NgramCounterOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Result<NgramFileCountResult> detailed = ProcessFileDetailed(
            path,
            isKnownWord,
            bigrams,
            trigrams,
            options,
            onBytesDelta: null,
            cancellationToken);

        return detailed.IsFailure
            ? detailed.ToFailure<long>()
            : Result<long>.Ok(detailed.Value.ValidTokens);
    }

    public Result<NgramFileCountResult> ProcessFileDetailed(
        string path,
        WordMembershipPredicate isKnownWord,
        Dictionary<ulong, int> bigrams,
        Dictionary<ulong, int> trigrams,
        NgramCounterOptions? options = null,
        Action<long>? onBytesDelta = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNullOrWhiteSpace(path);
        Guard.NotNull(isKnownWord);
        Guard.NotNull(bigrams);
        Guard.NotNull(trigrams);

        NgramCounterOptions effectiveOptions = options ?? new NgramCounterOptions();
        CultureInfo culture = effectiveOptions.EffectiveCulture;
        bool normalizeApostrophes = effectiveOptions.NormalizeApostrophes;
        NgramBoundaryMode boundaryMode = effectiveOptions.BoundaryMode;

        long validTokenCount = 0;

        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                StreamBufferSizeBytes,
                FileOptions.SequentialScan);
            using var reader = new StreamReader(stream);

            long totalFileLength = stream.Length;
            long lastReportedPosition = 0;

            var validHashes = new List<ulong>(128);
            Span<char> wordBuffer = stackalloc char[MaxWordBufferLength];
            int lineCounter = 0;
            string? line;

            while ((line = reader.ReadLine()) is not null)
            {
                if ((++lineCounter & (CancellationCheckIntervalLines - 1)) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (onBytesDelta is not null)
                    {
                        long currentPos = stream.Position;
                        long delta = currentPos - lastReportedPosition;
                        if (delta >= ProgressReportDeltaBytes)
                        {
                            onBytesDelta(delta);
                            lastReportedPosition = currentPos;
                        }
                    }
                }

                validHashes.Clear();
                ReadOnlySpan<char> lineSpan = line.AsSpan();
                int length = 0;
                bool wordOverflowed = false;

                for (int i = 0; i <= lineSpan.Length; i++)
                {
                    bool isWordChar = false;
                    char current = '\0';

                    if (i < lineSpan.Length)
                    {
                        current = lineSpan[i];
                        isWordChar = char.IsLetter(current) || IsApostrophe(current) || current == '-';
                    }

                    if (isWordChar)
                    {
                        if (length < MaxWordBufferLength)
                        {
                            char normalized = normalizeApostrophes && IsTypographicApostrophe(current)
                                ? '\''
                                : char.ToLower(current, culture);

                            wordBuffer[length++] = normalized;
                        }
                        else
                        {
                            wordOverflowed = true;
                        }

                        continue;
                    }

                    if (length > 0)
                    {
                        if (wordOverflowed)
                        {
                            AccumulateHashes(validHashes, bigrams, trigrams);
                            validHashes.Clear();
                        }
                        else
                        {
                            ReadOnlySpan<char> trimmedWord = TrimWordEdges(
                                wordBuffer[..length],
                                out bool hadLeadingJoiner,
                                out bool hadTrailingJoiner);

                            if (hadLeadingJoiner && validHashes.Count > 0)
                            {
                                AccumulateHashes(validHashes, bigrams, trigrams);
                                validHashes.Clear();
                            }

                            if (!trimmedWord.IsEmpty && isKnownWord(trimmedWord))
                            {
                                validHashes.Add(MurmurHash3.Hash(trimmedWord));
                                validTokenCount++;

                                if (hadTrailingJoiner)
                                {
                                    AccumulateHashes(validHashes, bigrams, trigrams);
                                    validHashes.Clear();
                                }
                            }
                            else
                            {
                                AccumulateHashes(validHashes, bigrams, trigrams);
                                validHashes.Clear();
                            }
                        }

                        length = 0;
                        wordOverflowed = false;
                    }

                    if (i < lineSpan.Length && IsBoundaryDelimiter(current, boundaryMode) && validHashes.Count > 0)
                    {
                        AccumulateHashes(validHashes, bigrams, trigrams);
                        validHashes.Clear();
                    }
                }

                AccumulateHashes(validHashes, bigrams, trigrams);
            }

            if (onBytesDelta is not null && totalFileLength > lastReportedPosition)
                onBytesDelta(totalFileLength - lastReportedPosition);

            return Result<NgramFileCountResult>.Ok(new NgramFileCountResult(validTokenCount, totalFileLength));
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure(path, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return CompilerErrors.IoFailure(path, ex.Message);
        }
    }

    private static bool IsBoundaryDelimiter(char c, NgramBoundaryMode mode)
    {
        if (char.IsWhiteSpace(c))
            return false;

        return mode switch
        {
            NgramBoundaryMode.StrictWordContiguous => true,
            NgramBoundaryMode.SentenceBoundaryOnly => c != ',',
            _ => true
        };
    }

    private static void AccumulateHashes(
        List<ulong> hashes,
        Dictionary<ulong, int> bigrams,
        Dictionary<ulong, int> trigrams)
    {
        if (hashes.Count < 2)
            return;

        for (int i = 0; i < hashes.Count - 1; i++)
        {
            ulong bHash = NgramHasher.HashBigram(hashes[i], hashes[i + 1]);
            ref int bVal = ref CollectionsMarshal.GetValueRefOrAddDefault(bigrams, bHash, out _);
            if (bVal < int.MaxValue)
                bVal++;

            if (i < hashes.Count - 2)
            {
                ulong tHash = NgramHasher.HashTrigram(hashes[i], hashes[i + 1], hashes[i + 2]);
                ref int tVal = ref CollectionsMarshal.GetValueRefOrAddDefault(trigrams, tHash, out _);
                if (tVal < int.MaxValue)
                    tVal++;
            }
        }
    }

    private static ReadOnlySpan<char> TrimWordEdges(
        ReadOnlySpan<char> word,
        out bool hadLeadingJoiner,
        out bool hadTrailingJoiner)
    {
        int start = 0;
        int end = word.Length - 1;

        while (start <= end && IsBoundaryJoiner(word[start]))
            start++;

        while (end >= start && IsBoundaryJoiner(word[end]))
            end--;

        hadLeadingJoiner = start > 0;
        hadTrailingJoiner = end < word.Length - 1;

        return start > end ? [] : word[start..(end + 1)];
    }

    private static bool IsBoundaryJoiner(char c) => IsApostrophe(c) || c == '-';
    private static bool IsTypographicApostrophe(char c) => c is '’' or 'ʼ';
    private static bool IsApostrophe(char c) => c is '\'' or '’' or 'ʼ';
}
