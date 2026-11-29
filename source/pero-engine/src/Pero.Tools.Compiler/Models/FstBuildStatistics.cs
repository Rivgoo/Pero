using Pero.Core.Identity;

namespace Pero.Tools.Compiler.Models;

public sealed record FstBuildStatistics(
    LanguageCode Language,
    uint EntryCount,
    uint LemmaCount,
    int ForwardRulesCount,
    int ReverseRulesCount,
    int ParadigmsCount,
    int TagsetsCount,
    int ForwardFstBytes,
    int LemmaFstBytes,
    uint PayloadCrc32,
    int SkippedLinesCount,
    int ForwardNodesCount = 0,
    int LemmaNodesCount = 0,
    TimeSpan Elapsed = default);
