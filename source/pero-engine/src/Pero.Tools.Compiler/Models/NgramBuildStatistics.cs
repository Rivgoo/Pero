using Pero.Core.Identity;

namespace Pero.Tools.Compiler.Models;

public sealed record NgramBuildStatistics(
    LanguageCode Language,
    string OutputPath,
    int ProcessedFilesCount,
    long ValidTokensProcessed,
    int BigramCount,
    int TrigramCount,
    int SpilledChunksCount,
    uint PayloadCrc32,
    uint ObservedMaxBigramCount = 0,
    uint ObservedMaxTrigramCount = 0,
    double EffectiveBigramMaxLog = 0d,
    double EffectiveTrigramMaxLog = 0d,
    TimeSpan Elapsed = default);
