using System.Collections.Frozen;
using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Spelling.Context;

/// <summary>
/// Ukrainian morphological context scorer, inflectional paradigm expander, and lexical-feature quality
/// evaluator operating strictly from externalized <c>morphology_agreement.json</c>.
/// </summary>
public sealed class UkMorphologicalContextScorer : IMorphologicalContextScorer<UkMorphologyTag>
{
    private static readonly FrozenSet<string> _infinitiveGoverningPredicates =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "треба", "потрібно", "можна", "варто", "слід", "необхідно", "важливо",
            "можливо", "неможливо", "доцільно", "бажано", "легко", "важко", "складно",
            "цікаво", "корисно", "пора", "годі", "нема", "нічого", "нікому", "ніде",
            "хочу", "хочеш", "хоче", "хочемо", "хочете", "хочуть",
            "можу", "можеш", "може", "можемо", "можете", "можуть",
            "мушу", "мусиш", "мусить", "мусимо", "мусите", "мусять",
            "маю", "маєш", "має", "маємо", "маєте", "мають",
            "буду", "будеш", "буде", "будемо", "будете", "будуть"
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // VESUM tags personal/reflexive/interrogative pronouns as noun:...:&pron;
    // exclude them from noun->adjective expectation so "якщо ви" never boosts "які ви".
    private static readonly FrozenSet<string> _ukrainianPronouns =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "я", "мене", "мені", "мною",
            "ти", "тебе", "тобі", "тобою",
            "він", "його", "йому", "ним", "нього", "ньому", "нім",
            "вона", "її", "їй", "нею", "неї", "ній",
            "воно",
            "ми", "нас", "нам", "нами",
            "ви", "вас", "вам", "вами",
            "вони", "їх", "їм", "ними", "них",
            "себе", "собі", "собою",
            "хто", "кого", "кому", "ким", "що", "чого", "чому", "чим",
            "ніхто", "ніщо", "нікого", "нічого", "дехто", "дещо", "хтось", "щось"
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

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

        if (prevToken is { Kind: TokenKind.Word })
        {
            if (_infinitiveGoverningPredicates.Contains(prevToken.NormalizedText))
                return new UkrainianAgreementContext(expectedPos: PartOfSpeech.Verb);

            IReadOnlyList<MorphologicalEntry> prevCandidates = morphologyLayer.GetCandidates(prevToken.DocumentIndex);
            if (TryGetResolvedTag(morphologyLayer, prevToken, out UkMorphologyTag? prevTag) && prevTag is not null)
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
                    if (AllCandidatesMatchPos(prevCandidates, PartOfSpeech.Adjective))
                    {
                        (GrammarCase[]? cases, GrammarGender? gender, GrammarNumber? number) =
                            AggregateNominalFeatures(prevCandidates, PartOfSpeech.Adjective);

                        return new UkrainianAgreementContext(
                            expectedPos: PartOfSpeech.Noun,
                            expectedCases: cases,
                            expectedGender: gender,
                            expectedNumber: number);
                    }

                    // Substantivized adjectives ("робочий", "новий", "військовий") carry both Adj and Noun tags in VESUM:
                    // provide non-penalizing agreement preference without hard POS mismatch penalty.
                    if (AllCandidatesAreAdjectiveOrNoun(prevCandidates))
                    {
                        (GrammarCase[]? cases, GrammarGender? gender, GrammarNumber? number) =
                            AggregateNominalFeatures(prevCandidates, PartOfSpeech.Adjective);

                        return new UkrainianAgreementContext(
                            expectedPos: null,
                            expectedCases: cases,
                            expectedGender: gender,
                            expectedNumber: number);
                    }
                }

                if (prevTag.PartOfSpeech is PartOfSpeech.Noun or PartOfSpeech.Pronoun &&
                    prevTag.Case == GrammarCase.Nominative &&
                    AllCandidatesAreNominal(prevToken, prevCandidates))
                {
                    return new UkrainianAgreementContext(
                        expectedPos: PartOfSpeech.Verb,
                        expectedGender: prevTag.Number == GrammarNumber.Plural ? null : prevTag.Gender,
                        expectedNumber: prevTag.Number != GrammarNumber.None ? prevTag.Number : null);
                }
            }
        }

        if (nextToken is { Kind: TokenKind.Word })
        {
            IReadOnlyList<MorphologicalEntry> nextCandidates = morphologyLayer.GetCandidates(nextToken.DocumentIndex);
            if (nextCandidates.Count > 0 && AllCandidatesAreNominal(nextToken, nextCandidates))
            {
                (GrammarCase[]? cases, GrammarGender? gender, GrammarNumber? number) =
                    AggregateNominalFeatures(nextCandidates, expectedNominal: null);

                return new UkrainianAgreementContext(
                    expectedPos: PartOfSpeech.Adjective,
                    expectedCases: cases,
                    expectedGender: gender,
                    expectedNumber: number);
            }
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

            if (seed.EditDistance <= 0.25f &&
                seed.HeuristicConfidence >= 0.85f &&
                ScoreAgreement(seed, ukContext) >= 0f)
            {
                continue;
            }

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

                    if (expanded.ContainsKey(form.Form))
                        continue;

                    bool isSameWord = string.Equals(form.Form, seed.Word, StringComparison.Ordinal);
                    int extraDiff = ComputeTailDifference(seed.Word.AsSpan(), form.Form.AsSpan());
                    float inflectionPenalty = isSameWord ? 0f : 0.35f + (0.12f * Math.Max(0, extraDiff - 1));

                    byte formFreq = lexicon.TryGetFrequencyAndTags(form.Form.AsSpan(), out byte actualFreq, out _)
                        ? actualFreq
                        : seed.Frequency;

                    float expandedConfidence = isSameWord ? seed.HeuristicConfidence : 0f;

                    expanded[form.Form] = new CorrectionCandidate<UkMorphologyTag>(
                        form.Form,
                        seed.EditDistance + inflectionPenalty,
                        formFreq,
                        seed.BaseScore + inflectionPenalty,
                        [form.Tag],
                        expandedConfidence,
                        "MorphExpansion");
                    addedForLemma++;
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

    public float ScoreLexicalFeatures(CorrectionCandidate<UkMorphologyTag> candidate)
    {
        if (candidate.Tagsets.Count == 0)
            return 0f;

        float minPenalty = float.MaxValue;
        for (int i = 0; i < candidate.Tagsets.Count; i++)
        {
            GrammarFeatures features = candidate.Tagsets[i].Features;
            float penalty = ComputeSingleTagFeaturePenalty(features);
            if (penalty < minPenalty)
                minPenalty = penalty;

            if (minPenalty <= 0f)
                return 0f;
        }

        return minPenalty == float.MaxValue ? 0f : minPenalty;
    }

    public bool AreMorphologicallyEquivalent(
        CorrectionCandidate<UkMorphologyTag> original,
        CorrectionCandidate<UkMorphologyTag> replacement)
    {
        if (original.Tagsets.Count == 0 || replacement.Tagsets.Count == 0)
            return false;

        for (int i = 0; i < original.Tagsets.Count; i++)
        {
            UkMorphologyTag o = original.Tagsets[i];
            for (int j = 0; j < replacement.Tagsets.Count; j++)
            {
                UkMorphologyTag r = replacement.Tagsets[j];
                if (o.PartOfSpeech != r.PartOfSpeech)
                    continue;

                if (o.Case != GrammarCase.None && r.Case != GrammarCase.None && o.Case != r.Case)
                    continue;

                if (o.Number != GrammarNumber.None && r.Number != GrammarNumber.None && o.Number != r.Number)
                    continue;

                if (o.Gender != GrammarGender.None && r.Gender != GrammarGender.None && o.Gender != r.Gender)
                    continue;

                return true;
            }
        }

        return false;
    }

    private static float ComputeSingleTagFeaturePenalty(GrammarFeatures features)
    {
        if ((features & (GrammarFeatures.Bad | GrammarFeatures.Vulgar | GrammarFeatures.Obscene)) != 0)
            return 0.85f;

        if ((features & (GrammarFeatures.Archaic | GrammarFeatures.Slang | GrammarFeatures.Substandard)) != 0)
            return 0.50f;

        if ((features & (GrammarFeatures.Alternative)) != 0)
            return 0.45f;

        if ((features & (GrammarFeatures.Rare | GrammarFeatures.Colloquial | GrammarFeatures.Variant)) != 0)
            return 0.25f;

        if ((features & GrammarFeatures.Orthography92) != 0)
            return 0.15f;

        return 0f;
    }

    private float ScoreSingleTag(UkMorphologyTag tag, UkrainianAgreementContext context)
    {
        float score = 0f;

        if (context.ExpectedPos.HasValue)
        {
            if (tag.PartOfSpeech != context.ExpectedPos.Value)
                return _profile.PosMismatchPenalty;
        }
        else if (tag.PartOfSpeech is PartOfSpeech.Adverb or PartOfSpeech.Conjunction or PartOfSpeech.Particle or PartOfSpeech.Preposition or PartOfSpeech.Verb)
        {
            // Soft nominal context (substantivized adjective before OOV): non-nominal POS receives neutral 0 rather than spurious bonus
            return 0f;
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

    private static (GrammarCase[]? Cases, GrammarGender? Gender, GrammarNumber? Number) AggregateNominalFeatures(
        IReadOnlyList<MorphologicalEntry> entries,
        PartOfSpeech? expectedNominal)
    {
        var distinctCases = new List<GrammarCase>(4);
        GrammarGender? commonGender = null;
        bool genderAmbiguous = false;
        GrammarNumber? commonNumber = null;
        bool numberAmbiguous = false;
        bool anyPlural = false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag tag)
                continue;

            if (expectedNominal.HasValue && tag.PartOfSpeech != expectedNominal.Value)
                continue;

            if (tag.Case != GrammarCase.None && !distinctCases.Contains(tag.Case))
                distinctCases.Add(tag.Case);

            if (tag.Number == GrammarNumber.Plural)
                anyPlural = true;

            if (tag.Number != GrammarNumber.None)
            {
                if (!commonNumber.HasValue)
                    commonNumber = tag.Number;
                else if (commonNumber.Value != tag.Number)
                    numberAmbiguous = true;
            }

            if (tag.Gender != GrammarGender.None)
            {
                if (!commonGender.HasValue)
                    commonGender = tag.Gender;
                else if (commonGender.Value != tag.Gender)
                    genderAmbiguous = true;
            }
        }

        GrammarCase[]? cases = distinctCases.Count > 0 ? [.. distinctCases] : null;
        GrammarNumber? number = !numberAmbiguous ? commonNumber : null;
        GrammarGender? gender = !anyPlural && !genderAmbiguous ? commonGender : null;
        return (cases, gender, number);
    }

    private static bool AllCandidatesMatchPos(IReadOnlyList<MorphologicalEntry> entries, PartOfSpeech pos)
    {
        if (entries.Count == 0)
            return false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag tag || tag.PartOfSpeech != pos)
                return false;
        }

        return true;
    }

    private static bool AllCandidatesAreAdjectiveOrNoun(IReadOnlyList<MorphologicalEntry> entries)
    {
        if (entries.Count == 0)
            return false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag tag ||
                tag.PartOfSpeech is not (PartOfSpeech.Adjective or PartOfSpeech.Noun))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AllCandidatesAreNominal(Token token, IReadOnlyList<MorphologicalEntry> entries)
    {
        if (entries.Count == 0)
            return false;

        string norm = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
        if (_ukrainianPronouns.Contains(norm))
            return false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag tag ||
                tag.PartOfSpeech is not (PartOfSpeech.Noun or PartOfSpeech.Pronoun))
            {
                return false;
            }
        }

        return true;
    }

    private static int ComputeTailDifference(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        int common = 0;
        int minLen = Math.Min(a.Length, b.Length);
        while (common < minLen && a[common] == b[common])
            common++;

        return Math.Max(a.Length - common, b.Length - common);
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
