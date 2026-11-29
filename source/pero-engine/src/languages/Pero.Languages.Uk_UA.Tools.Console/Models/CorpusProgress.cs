namespace Pero.Languages.Uk_UA.Tools.Console.Models;

public readonly record struct CorpusProgress(
    int ProcessedFiles,
    int TotalFiles,
    long ProcessedBytes,
    long TotalBytes,
    long CurrentMemoryBytes);
