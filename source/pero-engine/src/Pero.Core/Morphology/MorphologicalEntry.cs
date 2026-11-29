namespace Pero.Core.Morphology;

/// <summary>
/// Associates a word form's lemma with its decoded morphological tagset.
/// </summary>
public sealed record MorphologicalEntry
{
    public MorphologicalEntry(string lemma, MorphologicalTag tag)
    {
        ArgumentException.ThrowIfNullOrEmpty(lemma);
        ArgumentNullException.ThrowIfNull(tag);

        Lemma = lemma;
        Tag = tag;
    }

    public string Lemma { get; }
    public MorphologicalTag Tag { get; }
}
