using Pero.Core.Identity;

namespace Pero.Engine.Data.Ngrams;

public sealed record NgramModelMetadata(
    LanguageCode Language,
    int BigramCount,
    int TrigramCount,
    ushort FormatVersion);
