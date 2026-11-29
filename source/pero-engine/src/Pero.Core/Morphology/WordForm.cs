namespace Pero.Core.Morphology;

/// <summary>
/// Inflected surface word form paired with its strongly-typed morphological tag.
/// </summary>
public readonly record struct WordForm<TTag>(string Form, TTag Tag)
    where TTag : MorphologicalTag;
