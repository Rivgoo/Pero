using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Disambiguation;

/// <summary>
/// Narrows ambiguous adjective/noun homonyms when adjacent noun/adjective cues agree on case, number, and gender.
/// </summary>
public sealed class AdjectiveNounAgreementDisambiguationRule : IDisambiguationRule
{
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
            prevCandidates.Count == 0)
        {
            return candidates;
        }

        var prevAdjectives = ExtractAdjectiveTags(prevCandidates);
        if (prevAdjectives.Count == 0)
            return candidates;

        var filtered = new List<MorphologicalEntry>(candidates.Count);
        foreach (MorphologicalEntry entry in candidates)
        {
            if (entry.Tag is not UkMorphologyTag { PartOfSpeech: PartOfSpeech.Noun } nounTag)
                continue;

            if (MatchesAnyAdjective(nounTag, prevAdjectives))
                filtered.Add(entry);
        }

        return filtered.Count > 0 ? filtered : candidates;
    }

    private static List<UkMorphologyTag> ExtractAdjectiveTags(IReadOnlyList<MorphologicalEntry> entries)
    {
        var result = new List<UkMorphologyTag>();
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is UkMorphologyTag { PartOfSpeech: PartOfSpeech.Adjective } adj)
                result.Add(adj);
        }

        return result;
    }

    private static bool MatchesAnyAdjective(UkMorphologyTag nounTag, List<UkMorphologyTag> adjectives)
    {
        for (int i = 0; i < adjectives.Count; i++)
        {
            UkMorphologyTag adj = adjectives[i];
            if (nounTag.Case != GrammarCase.None && adj.Case != GrammarCase.None && nounTag.Case != adj.Case)
                continue;

            if (nounTag.Number != GrammarNumber.None && adj.Number != GrammarNumber.None && nounTag.Number != adj.Number)
                continue;

            if (nounTag.Number != GrammarNumber.Plural &&
                nounTag.Gender != GrammarGender.None &&
                adj.Gender != GrammarGender.None &&
                nounTag.Gender != adj.Gender)
            {
                continue;
            }

            return true;
        }

        return false;
    }
}
