using Pero.Core.Identity;
using Pero.Core.Morphology;

namespace Pero.Core.Engine;

public sealed record MorphologyLookupReport(
    LanguageCode Language,
    string QueryWord,
    string NormalizedWord,
    bool IsKnownInUserLexicon,
    IReadOnlyList<MorphologicalEntry> Entries);
