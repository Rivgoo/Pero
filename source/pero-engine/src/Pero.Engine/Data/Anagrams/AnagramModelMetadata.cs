using Pero.Core.Identity;

namespace Pero.Engine.Data.Anagrams;

public sealed record AnagramModelMetadata(
    LanguageCode Language,
    int EntryCount,
    ushort FormatVersion);
