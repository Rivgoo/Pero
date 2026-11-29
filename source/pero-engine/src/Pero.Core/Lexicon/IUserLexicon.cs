namespace Pero.Core.Lexicon;

/// <summary>
/// Mutable layered exception lexicon storing user-accepted words and custom vocabulary.
/// </summary>
public interface IUserLexicon
{
    IReadOnlyCollection<string> Words { get; }

    bool Contains(ReadOnlySpan<char> word);

    void Add(string word);

    bool Remove(string word);

    void Clear();

    void ReplaceAll(IEnumerable<string> words);
}
