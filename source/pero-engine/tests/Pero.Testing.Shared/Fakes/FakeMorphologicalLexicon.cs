using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;

namespace Pero.Testing.Shared.Fakes;

/// <summary>
/// Fast, Span-native in-memory <see cref="IMorphologicalLexicon{TTag}"/> avoiding Castle DynamicProxy
/// incompatibilities with <see cref="ReadOnlySpan{Char}"/> contracts.
/// </summary>
public sealed class FakeMorphologicalLexicon<TTag> : IMorphologicalLexicon<TTag>
    where TTag : MorphologicalTag
{
    private readonly Dictionary<string, EntryBucket> _forms;
    private readonly Dictionary<string, List<WordForm<TTag>>> _paradigms;
    private readonly LanguageCode _language;

    public FakeMorphologicalLexicon(
        LanguageCode? language = null,
        StringComparer? comparer = null)
    {
        _language = language ?? LanguageCode.UkUa;
        StringComparer effectiveComparer = comparer ?? StringComparer.Ordinal;
        _forms = new Dictionary<string, EntryBucket>(effectiveComparer);
        _paradigms = new Dictionary<string, List<WordForm<TTag>>>(effectiveComparer);
    }

    public LexiconMetadata Metadata => new(
        _language,
        checked((uint)_forms.Count),
        checked((uint)_paradigms.Count),
        FormatVersion: 2);

    public FakeMorphologicalLexicon<TTag> Add(
        string form,
        string lemma,
        TTag tag,
        byte frequency = 15)
    {
        ArgumentException.ThrowIfNullOrEmpty(form);
        ArgumentException.ThrowIfNullOrEmpty(lemma);
        ArgumentNullException.ThrowIfNull(tag);

        if (!_forms.TryGetValue(form, out EntryBucket? bucket))
        {
            bucket = new EntryBucket(frequency);
            _forms[form] = bucket;
        }
        else if (frequency > bucket.Frequency)
        {
            bucket.Frequency = frequency;
        }

        bucket.Entries.Add(new MorphologicalEntry(lemma, tag));
        bucket.Tags.Add(tag);

        if (!_paradigms.TryGetValue(lemma, out List<WordForm<TTag>>? forms))
        {
            forms = [];
            _paradigms[lemma] = forms;
        }

        forms.Add(new WordForm<TTag>(form, tag));
        return this;
    }

    public bool Contains(ReadOnlySpan<char> word)
    {
        if (word.IsEmpty)
            return false;

        Dictionary<string, EntryBucket>.AlternateLookup<ReadOnlySpan<char>> lookup =
            _forms.GetAlternateLookup<ReadOnlySpan<char>>();

        return lookup.ContainsKey(word);
    }

    public bool TryGetFrequencyAndTags(ReadOnlySpan<char> word, out byte frequency, out TTag[] tags)
    {
        Dictionary<string, EntryBucket>.AlternateLookup<ReadOnlySpan<char>> lookup =
            _forms.GetAlternateLookup<ReadOnlySpan<char>>();

        if (!word.IsEmpty && lookup.TryGetValue(word, out EntryBucket? bucket))
        {
            frequency = bucket.Frequency;
            tags = [.. bucket.Tags];
            return true;
        }

        frequency = 0;
        tags = [];
        return false;
    }

    public IReadOnlyList<MorphologicalEntry> Analyze(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return _forms.TryGetValue(word, out EntryBucket? bucket) ? [.. bucket.Entries] : [];
    }

    public IReadOnlyList<WordForm<TTag>> GetAllForms(string lemma)
    {
        ArgumentNullException.ThrowIfNull(lemma);
        return _paradigms.TryGetValue(lemma, out List<WordForm<TTag>>? forms) ? [.. forms] : [];
    }

    private sealed class EntryBucket(byte frequency)
    {
        public byte Frequency { get; set; } = frequency;
        public List<MorphologicalEntry> Entries { get; } = [];
        public List<TTag> Tags { get; } = [];
    }
}
