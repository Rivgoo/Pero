using Pero.Core.Diagnostics;
using Pero.Core.Identity;
using Pero.Core.Lexicon;

namespace Pero.Core.Languages;

public sealed record LanguageMetadata(
    LanguageCode Code,
    string NativeName,
    LanguageCapabilities Capabilities,
    LexiconMetadata Lexicon,
    long BigramCount,
    long TrigramCount,
    IReadOnlyList<RuleDescriptor> Rules);
