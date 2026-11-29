using Pero.Core.Document;
using Pero.Core.Morphology;

namespace Pero.Languages.Uk_UA.Components.Disambiguation;

/// <summary>
/// Context-aware disambiguation rule filtering implausible homonymous morphological tags
/// without mutating immutable tokens.
/// </summary>
public interface IDisambiguationRule
{
    IReadOnlyList<MorphologicalEntry> Apply(
        Sentence sentence,
        Token token,
        IReadOnlyList<MorphologicalEntry> candidates,
        IReadOnlyDictionary<int, IReadOnlyList<MorphologicalEntry>> sentenceCandidates);
}
