namespace Pero.Tools.Compiler.Models;

public enum NgramBuildPhase
{
    CountingCorpus = 0,
    SpillingChunk = 1,
    MergingBigrams = 2,
    MergingTrigrams = 3,
    WritingBinary = 4,
    Completed = 5
}

public readonly record struct NgramBuildProgress(
    NgramBuildPhase Phase,
    int ProcessedFiles,
    int TotalFiles,
    long ProcessedBytes = 0,
    long TotalBytes = 0,
    long ProcessedItems = 0,
    long TotalItems = 0,
    long ValidTokensProcessed = 0,
    int SpilledChunks = 0,
    long CurrentMemoryBytes = 0);
