using Pero.Core.Identity;
using Pero.Core.Languages;

namespace Pero.Core.Engine;

public sealed record EngineCatalog(
    string EngineVersion,
    IReadOnlyList<LanguageCode> RegisteredLanguages,
    IReadOnlyList<LanguageMetadata> InitializedLanguages);
