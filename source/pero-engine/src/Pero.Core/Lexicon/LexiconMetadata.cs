using Pero.Core.Identity;

namespace Pero.Core.Lexicon;

public sealed record LexiconMetadata(
    LanguageCode Language,
    uint EntryCount,
    uint LemmaCount,
    ushort FormatVersion);
