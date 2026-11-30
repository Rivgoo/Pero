using Pero.Core.Document;

namespace Pero.Engine.Incremental;

/// <summary>
/// Thread-confined, reference-counted valid vocabulary across all analyzed chunks in an incremental session.
/// Implements <see cref="ISessionVocabularyLayer"/> so dirty chunks benefit from document-wide word consistency
/// without invalidating clean chunks when unrelated paragraphs add valid words.
/// </summary>
internal sealed class SessionVocabularyIndex : ISessionVocabularyLayer
{
    private readonly Dictionary<string, int> _wordRefCounts = new(StringComparer.OrdinalIgnoreCase);

    public string LayerId => "pero.incremental.session-vocabulary";
    public int ValidWordCount => _wordRefCounts.Count;

    public bool ContainsValidWord(string normalizedWord) =>
        !string.IsNullOrEmpty(normalizedWord) && _wordRefCounts.ContainsKey(normalizedWord);

    public void AddWords(IReadOnlyList<string> words)
    {
        for (int i = 0; i < words.Count; i++)
        {
            string word = words[i];
            if (_wordRefCounts.TryGetValue(word, out int count))
                _wordRefCounts[word] = count + 1;
            else
                _wordRefCounts[word] = 1;
        }
    }

    public void RemoveWords(IReadOnlyList<string> words)
    {
        for (int i = 0; i < words.Count; i++)
        {
            string word = words[i];
            if (!_wordRefCounts.TryGetValue(word, out int count))
                continue;

            if (count <= 1)
                _wordRefCounts.Remove(word);
            else
                _wordRefCounts[word] = count - 1;
        }
    }

    public void Clear() => _wordRefCounts.Clear();
}
