using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Spelling.Context;

/// <summary>
/// Re-integrated Ukrainian morphological context scorer & inflectional paradigm expander
/// operating strictly from externalized <c>morphology_agreement.json</c>.
/// </summary>
public sealed class UkMorphologicalContextScorer : IMorphologicalContextScorer<UkMorphologyTag>
{
    private readonly MorphologyAgreementProfile _profile;

    public UkMorphologicalContextScorer(MorphologyAgreementProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
    }

    public IMorphologicalAgreementContext BuildContext(
        Sentence? sentence,
        Token targetToken,
        IMorphologyLayer? morphologyLayer)
    {
        if (sentence is null || morphologyLayer is null)
            return UkrainianAgreementContext.Unconstrained;

        Token? prevToken = sentence.GetPreviousSignificantToken(targetToken);
        Token? nextToken = sentence.GetNextSignificantToken(targetToken);

        if (prevToken is not null &&
            TryGetResolvedTag(morphologyLayer, prevToken, out UkMorphologyTag? prevTag) &&
            prevTag is not null)
        {
            if (prevTag.PartOfSpeech == PartOfSpeech.Preposition &&
                _profile.PrepositionCases.TryGetValue(prevToken.NormalizedText, out GrammarCase[]? reqCases))
            {
                return new UkrainianAgreementContext(expectedCases: reqCases);
            }

            if (prevTag.PartOfSpeech == PartOfSpeech.Numeral &&
                _profile.NumeralAgreements.TryGetValue(prevToken.NormalizedText, out NumeralExpectation? numExp))
            {
                return new UkrainianAgreementContext(
                    expectedPos: numExp.ExpectedPos,
                    expectedCases: numExp.Cases,
                    expectedNumber: numExp.Number);
            }

            if (prevTag.PartOfSpeech == PartOfSpeech.Adjective)
            {
                return new UkrainianAgreementContext(
                    expectedPos: PartOfSpeech.Noun,
                    expectedCases: prevTag.Case != GrammarCase.None ? [prevTag.Case] : null,
                    expectedGender: prevTag.Number == GrammarNumber.Plural ? null : prevTag.Gender,
                    expectedNumber: prevTag.Number != GrammarNumber.None ? prevTag.Number : null);
            }

            if (prevTag.PartOfSpeech is PartOfSpeech.Noun or PartOfSpeech.Pronoun &&
                prevTag.Case == GrammarCase.Nominative)
            {
                return new UkrainianAgreementContext(
                    expectedPos: PartOfSpeech.Verb,
                    expectedGender: prevTag.Number == GrammarNumber.Plural ? null : prevTag.Gender,
                    expectedNumber: prevTag.Number != GrammarNumber.None ? prevTag.Number : null);
            }
        }

        if (nextToken is not null &&
            TryGetResolvedTag(morphologyLayer, nextToken, out UkMorphologyTag? nextTag) &&
            nextTag is not null &&
            nextTag.PartOfSpeech is PartOfSpeech.Noun or PartOfSpeech.Pronoun)
        {
            return new UkrainianAgreementContext(
                expectedPos: PartOfSpeech.Adjective,
                expectedCases: nextTag.Case != GrammarCase.None ? [nextTag.Case] : null,
                expectedGender: nextTag.Number == GrammarNumber.Plural ? null : nextTag.Gender,
                expectedNumber: nextTag.Number != GrammarNumber.None ? nextTag.Number : null);
        }

        return UkrainianAgreementContext.Unconstrained;
    }

    public IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> ExpandCandidates(
        IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> initialCandidates,
        IMorphologicalAgreementContext context,
        IMorphologicalLexicon<UkMorphologyTag> lexicon)
    {
        if (context is not UkrainianAgreementContext ukContext || ukContext.IsUnconstrained || initialCandidates.Count == 0)
            return initialCandidates;

        var expanded = new Dictionary<string, CorrectionCandidate<UkMorphologyTag>>(StringComparer.Ordinal);
        foreach (CorrectionCandidate<UkMorphologyTag> candidate in initialCandidates)
            expanded[candidate.Word] = candidate;

        var processedLemmas = new HashSet<string>(StringComparer.Ordinal);
        int topCandidatesToExpand = Math.Min(initialCandidates.Count, 3);

        for (int i = 0; i < topCandidatesToExpand; i++)
        {
            CorrectionCandidate<UkMorphologyTag> seed = initialCandidates[i];
            if (seed.Source == "SymSpell.Split")
                continue;

            IReadOnlyList<MorphologicalEntry> analyses = lexicon.Analyze(seed.Word);
            if (analyses.Count == 0)
                continue;

            foreach (MorphologicalEntry analysis in analyses)
            {
                if (!processedLemmas.Add(analysis.Lemma))
                    continue;

                IReadOnlyList<WordForm<UkMorphologyTag>> allForms = lexicon.GetAllForms(analysis.Lemma);
                int addedForLemma = 0;

                foreach (WordForm<UkMorphologyTag> form in allForms)
                {
                    if (addedForLemma >= _profile.MaxExpandedFormsPerLemma)
                        break;

                    if (ukContext.ExpectedPos.HasValue && form.Tag.PartOfSpeech != ukContext.ExpectedPos.Value)
                        continue;

                    if (!MatchesExpectation(form.Tag, ukContext))
                        continue;

                    if (!expanded.ContainsKey(form.Form))
                    {
                        float inflectionPenalty = string.Equals(form.Form, seed.Word, StringComparison.Ordinal) ? 0f : 0.25f;
                        expanded[form.Form] = new CorrectionCandidate<UkMorphologyTag>(
                            form.Form,
                            seed.EditDistance + inflectionPenalty,
                            seed.Frequency,
                            seed.BaseScore + inflectionPenalty,
                            [form.Tag],
                            seed.HeuristicConfidence,
                            "MorphExpansion");
                        addedForLemma++;
                    }
                }
            }
        }

        return [.. expanded.Values];
    }

    public float ScoreAgreement(
        CorrectionCandidate<UkMorphologyTag> candidate,
        IMorphologicalAgreementContext context)
    {
        if (context is not UkrainianAgreementContext ukContext || ukContext.IsUnconstrained || candidate.Tagsets.Count == 0)
            return 0f;

        float bestScore = -1.0f;

        for (int i = 0; i < candidate.Tagsets.Count; i++)
        {
            float tagScore = ScoreSingleTag(candidate.Tagsets[i], ukContext);
            if (tagScore > bestScore)
                bestScore = tagScore;
        }

        return Math.Clamp(bestScore, -1.0f, 1.0f);
    }

    private float ScoreSingleTag(UkMorphologyTag tag, UkrainianAgreementContext context)
    {
        float score = 0f;

        if (context.ExpectedPos.HasValue)
        {
            if (tag.PartOfSpeech != context.ExpectedPos.Value)
                return _profile.PosMismatchPenalty;
        }

        if (context.ExpectedCases is not null)
        {
            if (tag.Case is GrammarCase.None or GrammarCase.Uninflected)
                score += _profile.UninflectedPenalty;
            else if (ContainsCase(context.ExpectedCases, tag.Case))
                score += _profile.CaseMatchBonus;
            else
                score += _profile.CaseMismatchPenalty;
        }

        if (context.ExpectedGender.HasValue && context.ExpectedGender.Value != GrammarGender.None && tag.Gender != GrammarGender.None)
        {
            score += tag.Gender == context.ExpectedGender.Value
                ? _profile.GenderMatchBonus
                : _profile.GenderMismatchPenalty;
        }

        if (context.ExpectedNumber.HasValue && context.ExpectedNumber.Value != GrammarNumber.None && tag.Number != GrammarNumber.None)
        {
            score += tag.Number == context.ExpectedNumber.Value
                ? _profile.NumberMatchBonus
                : _profile.NumberMismatchPenalty;
        }

        return score;
    }

    private static bool MatchesExpectation(UkMorphologyTag tag, UkrainianAgreementContext context)
    {
        if (context.ExpectedCases is not null && !ContainsCase(context.ExpectedCases, tag.Case))
            return false;

        if (context.ExpectedNumber.HasValue &&
            context.ExpectedNumber.Value != GrammarNumber.None &&
            tag.Number != GrammarNumber.None &&
            tag.Number != context.ExpectedNumber.Value)
        {
            return false;
        }

        if (context.ExpectedGender.HasValue &&
            context.ExpectedGender.Value != GrammarGender.None &&
            tag.Gender != GrammarGender.None &&
            tag.Gender != context.ExpectedGender.Value)
        {
            return false;
        }

        return true;
    }

    private static bool ContainsCase(IReadOnlyList<GrammarCase> allowed, GrammarCase candidateCase)
    {
        for (int i = 0; i < allowed.Count; i++)
        {
            if (allowed[i] == candidateCase)
                return true;
        }

        return false;
    }

    private static bool TryGetResolvedTag(
        IMorphologyLayer layer,
        Token token,
        out UkMorphologyTag? tag)
    {
        tag = layer.GetResolved(token.DocumentIndex)?.Tag as UkMorphologyTag;
        return tag is not null;
    }
}
