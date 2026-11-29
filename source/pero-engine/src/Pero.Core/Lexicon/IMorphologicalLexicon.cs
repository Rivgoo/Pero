using Pero.Core.Morphology;

namespace Pero.Core.Lexicon;

/// <summary>
/// Read-only morphological dictionary contract encapsulating storage details (FST, trie, etc.).
/// </summary>
public interface IMorphologicalLexicon<TTag> where TTag : MorphologicalTag
{
    LexiconMetadata Metadata { get; }

    bool Contains(ReadOnlySpan<char> word);

    bool TryGetFrequencyAndTags(ReadOnlySpan<char> word, out byte frequency, out TTag[] tags);

    IReadOnlyList<MorphologicalEntry> Analyze(string word);

    IReadOnlyList<WordForm<TTag>> GetAllForms(string lemma);
}
