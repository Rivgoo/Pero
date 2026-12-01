using Pero.Core.Identity;

namespace Pero.Tools.Compiler.Models;

public sealed record AnagramBuildStatistics(
    LanguageCode Language,
    int EntryCount,
    int UniqueSignatureCount,
    int StringPoolBytes,
    uint PayloadCrc32,
    TimeSpan Elapsed = default);
