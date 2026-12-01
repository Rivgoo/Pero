using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Data.Caching;
using Pero.Engine.Data.Fst;

namespace Pero.Engine.Data.Lexicon;

/// <summary>
/// Layered vocabulary facade unifying session ignores, user exceptions, and the compiled binary lexicon
/// behind bounded positive and negative morphology lookup caches.
/// </summary>
public sealed class CompositeLexicon<TTag> : IMorphologicalLexicon<TTag>
    where TTag : MorphologicalTag
{
    private const int DefaultPositiveCacheCapacity = 16_384;
    private const int DefaultNegativeCacheCapacity = 1_024;

    private readonly IMorphologicalLexicon<TTag> _baseLexicon;
    private readonly BoundedLookupCache<string, IReadOnlyList<MorphologicalEntry>> _positiveCache;
    private readonly BoundedLookupCache<string, byte> _negativeCache;

    public CompositeLexicon(
        IMorphologicalLexicon<TTag> baseLexicon,
        int positiveCacheCapacity = DefaultPositiveCacheCapacity,
        int negativeCacheCapacity = DefaultNegativeCacheCapacity)
    {
        ArgumentNullException.ThrowIfNull(baseLexicon);

        _baseLexicon = baseLexicon;
        _positiveCache = new BoundedLookupCache<string, IReadOnlyList<MorphologicalEntry>>(positiveCacheCapacity, StringComparer.Ordinal);
        _negativeCache = new BoundedLookupCache<string, byte>(negativeCacheCapacity, StringComparer.Ordinal);
    }

    public LexiconMetadata Metadata => _baseLexicon.Metadata;

    public FstMorphologicalLexicon<TTag>? BaseFstLexicon => _baseLexicon as FstMorphologicalLexicon<TTag>;

    public bool Contains(ReadOnlySpan<char> word) => _baseLexicon.Contains(word);

    public bool IsKnownWord(
        ReadOnlySpan<char> word,
        IUserLexicon? userLexicon = null,
        IReadOnlySet<string>? sessionIgnoredWords = null)
    {
        if (word.IsEmpty)
            return false;

        if (ContainsInSet(sessionIgnoredWords, word))
            return true;

        if (userLexicon is not null && userLexicon.Contains(word))
            return true;

        return _baseLexicon.Contains(word);
    }

    public bool TryGetFrequencyAndTags(ReadOnlySpan<char> word, out byte frequency, out TTag[] tags) =>
        _baseLexicon.TryGetFrequencyAndTags(word, out frequency, out tags);

    public IReadOnlyList<MorphologicalEntry> Analyze(string word)
    {
        ArgumentNullException.ThrowIfNull(word);

        if (word.Length == 0)
            return [];

        if (_negativeCache.TryGetValue(word, out _))
            return [];

        if (_positiveCache.TryGetValue(word, out IReadOnlyList<MorphologicalEntry>? cached))
            return cached;

        IReadOnlyList<MorphologicalEntry> entries = _baseLexicon.Analyze(word);
        if (entries.Count == 0)
        {
            _negativeCache.Set(word, 1);
            return [];
        }

        _positiveCache.Set(word, entries);
        return entries;
    }

    public IReadOnlyList<WordForm<TTag>> GetAllForms(string lemma)
    {
        ArgumentNullException.ThrowIfNull(lemma);
        return _baseLexicon.GetAllForms(lemma);
    }

    public CacheStatistics CreatePositiveCacheStatistics() => _positiveCache.CreateStatistics();

    public CacheStatistics CreateNegativeCacheStatistics() => _negativeCache.CreateStatistics();

    public void ClearCaches()
    {
        _positiveCache.Clear();
        _negativeCache.Clear();
    }

    private static bool ContainsInSet(IReadOnlySet<string>? set, ReadOnlySpan<char> word)
    {
        if (set is null || set.Count == 0)
            return false;

        if (set is HashSet<string> hashSet &&
            hashSet.TryGetAlternateLookup<ReadOnlySpan<char>>(out HashSet<string>.AlternateLookup<ReadOnlySpan<char>> altLookup))
        {
            return altLookup.Contains(word);
        }

        return set.Contains(word.ToString());
    }
}
