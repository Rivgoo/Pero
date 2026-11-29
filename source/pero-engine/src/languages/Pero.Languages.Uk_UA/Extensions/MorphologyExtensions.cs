using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Extensions;

/// <summary>
/// Allocation-free extension helpers reading disambiguated morphology from <see cref="IMorphologyLayer"/>.
/// </summary>
public static class MorphologyExtensions
{
    public static MorphologicalEntry? GetResolvedMorph(this AnalyzedDocument document, Token token)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(token);

        return document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? layer)
            ? layer.GetResolved(token.DocumentIndex)
            : null;
    }

    public static IReadOnlyList<MorphologicalEntry> GetMorphCandidates(this AnalyzedDocument document, Token token)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(token);

        return document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? layer)
            ? layer.GetCandidates(token.DocumentIndex)
            : [];
    }

    public static bool IsWordKnown(this AnalyzedDocument document, Token token)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(token);

        return token.Kind == TokenKind.Word &&
               document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? layer) &&
               layer.IsKnownWord(token.DocumentIndex);
    }

    public static UkMorphologyTag? GetUkTag(this MorphologicalEntry? entry) =>
        entry?.Tag as UkMorphologyTag;

    public static bool Is(this AnalyzedDocument document, Token token, PartOfSpeech pos) =>
        document.GetResolvedMorph(token)?.Tag is UkMorphologyTag tag && tag.PartOfSpeech == pos;

    public static bool Has(this AnalyzedDocument document, Token token, GrammarCase grammarCase) =>
        document.GetResolvedMorph(token)?.Tag is UkMorphologyTag tag && tag.Case == grammarCase;

    public static bool Has(this AnalyzedDocument document, Token token, GrammarGender gender) =>
        document.GetResolvedMorph(token)?.Tag is UkMorphologyTag tag && tag.Gender == gender;

    public static bool Has(this AnalyzedDocument document, Token token, GrammarNumber number) =>
        document.GetResolvedMorph(token)?.Tag is UkMorphologyTag tag && tag.Number == number;

    public static bool HasFeature(this AnalyzedDocument document, Token token, GrammarFeatures feature) =>
        document.GetResolvedMorph(token)?.Tag is UkMorphologyTag tag && (tag.Features & feature) == feature;
}
