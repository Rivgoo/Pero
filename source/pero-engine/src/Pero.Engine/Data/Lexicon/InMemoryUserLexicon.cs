using Pero.Core.Lexicon;

namespace Pero.Engine.Data.Lexicon;

/// <summary>
/// Thread-safe personal exception dictionary using case-insensitive alternate span lookups
/// to verify user-accepted vocabulary with zero heap allocations on hot paths.
/// </summary>
public sealed class InMemoryUserLexicon : IUserLexicon
{
    private readonly Lock _syncRoot = new();
    private readonly HashSet<string> _words = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> Words
    {
        get
        {
            lock (_syncRoot)
                return [.. _words];
        }
    }

    public bool Contains(ReadOnlySpan<char> word)
    {
        if (word.IsEmpty)
            return false;

        lock (_syncRoot)
        {
            if (_words.Count == 0)
                return false;

            HashSet<string>.AlternateLookup<ReadOnlySpan<char>> lookup = _words.GetAlternateLookup<ReadOnlySpan<char>>();
            return lookup.Contains(word);
        }
    }

    public void Add(string word)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(word);
        string normalized = word.Trim();

        lock (_syncRoot)
            _words.Add(normalized);
    }

    public bool Remove(string word)
    {
        if (string.IsNullOrWhiteSpace(word))
            return false;

        string normalized = word.Trim();

        lock (_syncRoot)
            return _words.Remove(normalized);
    }

    public void Clear()
    {
        lock (_syncRoot)
            _words.Clear();
    }

    public void ReplaceAll(IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);

        var cleaned = new List<string>();
        foreach (string word in words)
        {
            if (!string.IsNullOrWhiteSpace(word))
                cleaned.Add(word.Trim());
        }

        lock (_syncRoot)
        {
            _words.Clear();
            foreach (string item in cleaned)
                _words.Add(item);
        }
    }
}
