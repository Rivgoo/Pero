using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Disambiguation;

/// <summary>
/// Eliminates impossible grammatical cases for nouns/adjectives/pronouns immediately governed by a Ukrainian preposition.
/// </summary>
public sealed class PrepositionCaseDisambiguationRule : IDisambiguationRule
{
    private readonly MorphologyAgreementProfile _agreementProfile;

    public PrepositionCaseDisambiguationRule(MorphologyAgreementProfile agreementProfile)
    {
        ArgumentNullException.ThrowIfNull(agreementProfile);
        _agreementProfile = agreementProfile;
    }

    public IReadOnlyList<MorphologicalEntry> Apply(
        Sentence sentence,
        Token token,
        IReadOnlyList<MorphologicalEntry> candidates,
        IReadOnlyDictionary<int, IReadOnlyList<MorphologicalEntry>> sentenceCandidates)
    {
        if (candidates.Count <= 1)
            return candidates;

        Token? prev = sentence.GetPreviousSignificantToken(token);
        if (prev is null || prev.Kind != TokenKind.Word)
            return candidates;

        if (!sentenceCandidates.TryGetValue(prev.DocumentIndex, out IReadOnlyList<MorphologicalEntry>? prevCandidates) ||
            !HasPrepositionTag(prevCandidates))
        {
            return candidates;
        }

        if (!_agreementProfile.PrepositionCases.TryGetValue(prev.NormalizedText, out GrammarCase[]? allowedCases) ||
            allowedCases.Length == 0)
        {
            return candidates;
        }

        var filtered = new List<MorphologicalEntry>(candidates.Count);
        foreach (MorphologicalEntry entry in candidates)
        {
            if (entry.Tag is not UkMorphologyTag ukTag)
                continue;

            bool isCaseBearingPos = ukTag.PartOfSpeech is PartOfSpeech.Noun or PartOfSpeech.Adjective or PartOfSpeech.Pronoun or PartOfSpeech.Numeral;
            if (!isCaseBearingPos)
                continue;

            if (Array.IndexOf(allowedCases, ukTag.Case) >= 0)
                filtered.Add(entry);
        }

        return filtered.Count > 0 ? filtered : candidates;
    }

    private static bool HasPrepositionTag(IReadOnlyList<MorphologicalEntry> entries)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is UkMorphologyTag { PartOfSpeech: PartOfSpeech.Preposition })
                return true;
        }

        return false;
    }
}
