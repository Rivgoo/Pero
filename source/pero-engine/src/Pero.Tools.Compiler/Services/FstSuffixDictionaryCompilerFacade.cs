using System.Diagnostics;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Guards;
using Pero.Core.Common.Results;
using Pero.Tools.Compiler.Errors;
using Pero.Tools.Compiler.Models;

namespace Pero.Tools.Compiler.Services;

/// <summary>
/// Application facade orchestrating staged memory-minimized morphological parsing,
/// sequential Forward-then-Lemma DAWG serialization, and Format v2 binary compression.
/// </summary>
public sealed class FstSuffixDictionaryCompilerFacade
{
    private readonly FstSuffixDictionaryParser _parser;
    private readonly FstSerializer _serializer;

    public FstSuffixDictionaryCompilerFacade(
        FstSuffixDictionaryParser parser,
        FstSerializer serializer)
    {
        Guard.NotNull(parser);
        Guard.NotNull(serializer);

        _parser = parser;
        _serializer = serializer;
    }

    public Result<FstBuildStatistics> Compile(
        IEnumerable<string> rawLines,
        Stream outputStream,
        FstBuildOptions options,
        IReadOnlyDictionary<string, byte>? frequencies = null,
        CancellationToken cancellationToken = default) =>
        Compile(rawLines, outputStream, options, frequencies, progress: null, totalInputBytes: 0, cancellationToken);

    public Result<FstBuildStatistics> Compile(
        IEnumerable<string> rawLines,
        Stream outputStream,
        FstBuildOptions options,
        IReadOnlyDictionary<string, byte>? frequencies,
        IProgress<FstBuildProgress>? progress,
        long totalInputBytes = 0,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(rawLines);
        Guard.NotNull(outputStream);
        Guard.NotNull(options);

        return CompileCore(
            () => _parser.ParseEntries(rawLines, options, totalInputBytes, progress, cancellationToken),
            outputStream,
            options,
            frequencies,
            progress,
            cancellationToken);
    }

    public Result<FstBuildStatistics> Compile(
        Stream inputStream,
        Stream outputStream,
        FstBuildOptions options,
        IReadOnlyDictionary<string, byte>? frequencies = null,
        IProgress<FstBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(inputStream);
        Guard.NotNull(outputStream);
        Guard.NotNull(options);

        return CompileCore(
            () => _parser.ParseEntries(inputStream, options, progress, cancellationToken),
            outputStream,
            options,
            frequencies,
            progress,
            cancellationToken);
    }

    private Result<FstBuildStatistics> CompileCore(
        Func<Result<FstSuffixDictionaryBuildData>> parseEntriesStep,
        Stream outputStream,
        FstBuildOptions options,
        IReadOnlyDictionary<string, byte>? frequencies,
        IProgress<FstBuildProgress>? progress,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            Result<FstSuffixDictionaryBuildData> entriesResult = parseEntriesStep();
            if (entriesResult.IsFailure)
                return entriesResult.ToFailure<FstBuildStatistics>();

            FstSuffixDictionaryBuildData buildData = entriesResult.Value;

            _parser.BuildForwardTree(buildData, frequencies, progress, cancellationToken);
            if (buildData.ForwardRoot is null)
                return CompilerErrors.EmptyFstRoot("Forward");

            Result<SerializedGraphArtifact> forwardSerResult = _serializer.SerializeForwardGraph(
                buildData.ForwardRoot,
                progress,
                cancellationToken);

            // Release the entire Forward DAWG before allocating the Lemma DAWG to halve peak heap RAM
            buildData.ReleaseForwardTree();
            if (forwardSerResult.IsFailure)
                return forwardSerResult.ToFailure<FstBuildStatistics>();

            _parser.BuildLemmaTree(buildData, progress, cancellationToken);
            if (buildData.LemmaRoot is null)
                return CompilerErrors.EmptyFstRoot("Lemma");

            Result<SerializedGraphArtifact> lemmaSerResult = _serializer.SerializeLemmaGraph(
                buildData.LemmaRoot,
                progress,
                cancellationToken);

            buildData.ReleaseLemmaTree();
            if (lemmaSerResult.IsFailure)
                return lemmaSerResult.ToFailure<FstBuildStatistics>();

            Result<FstSerializedStats> writeResult = _serializer.WriteFlatBinaryFromSerializedGraphs(
                outputStream,
                options.Language,
                buildData,
                forwardSerResult.Value,
                lemmaSerResult.Value,
                progress,
                cancellationToken);

            if (writeResult.IsFailure)
                return writeResult.ToFailure<FstBuildStatistics>();

            stopwatch.Stop();

            progress?.Report(new FstBuildProgress(
                FstBuildPhase.Completed,
                1,
                1,
                GC.GetTotalMemory(forceFullCollection: false)));

            FstSerializedStats stats = writeResult.Value;
            return Result<FstBuildStatistics>.Ok(new FstBuildStatistics(
                options.Language,
                buildData.EntryCount,
                buildData.LemmaCount,
                buildData.Rules.Count,
                buildData.ReverseRules.Count,
                buildData.Paradigms.Count,
                buildData.TagsetsCount,
                stats.ForwardFstBytes,
                stats.LemmaFstBytes,
                stats.PayloadCrc32,
                buildData.SkippedLinesCount,
                stats.ForwardNodesCount,
                stats.LemmaNodesCount,
                stopwatch.Elapsed));
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure("FstCompile", ex.Message);
        }
    }
}
