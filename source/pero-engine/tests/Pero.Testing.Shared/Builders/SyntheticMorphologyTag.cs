using Pero.Core.Morphology;

namespace Pero.Testing.Shared.Builders;

/// <summary>
/// Minimal language-neutral flyweight <see cref="MorphologicalTag"/> for testing core engine and compiler pipelines
/// without coupling to language-specific assemblies.
/// </summary>
public sealed class SyntheticMorphologyTag : MorphologicalTag, IEquatable<SyntheticMorphologyTag>
{
    public SyntheticMorphologyTag(string partOfSpeech, string features = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partOfSpeech);
        ArgumentNullException.ThrowIfNull(features);

        PartOfSpeech = partOfSpeech;
        Features = features;
    }

    public string PartOfSpeech { get; }
    public string Features { get; }

    public bool Equals(SyntheticMorphologyTag? other)
    {
        if (ReferenceEquals(this, other))
            return true;

        if (other is null)
            return false;

        return string.Equals(PartOfSpeech, other.PartOfSpeech, StringComparison.Ordinal) &&
               string.Equals(Features, other.Features, StringComparison.Ordinal);
    }

    public override bool Equals(object? obj) => Equals(obj as SyntheticMorphologyTag);

    public override int GetHashCode() =>
        HashCode.Combine(
            StringComparer.Ordinal.GetHashCode(PartOfSpeech),
            StringComparer.Ordinal.GetHashCode(Features));

    public override string ToString() =>
        string.IsNullOrEmpty(Features) ? PartOfSpeech : $"{PartOfSpeech}:{Features}";
}
