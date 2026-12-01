using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Penalty;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Spelling.Context;

/// <summary>
/// Ukrainian morphological context scorer, targeted inflectional paradigm expander (with exact
/// kinematics-weighted Damerau-Levenshtein edit-cost calibration), and lexical-feature quality
/// evaluator backed by <see cref="IUkSyntacticChunkLayer"/> and <c>morphology_agreement.json</c>.
/// </summary>
public sealed class UkMorphologicalContextScorer : IMorphologicalContextScorer<UkMorphologyTag>
{
    private const int MaxSeedCandidatesToExpand = 5;
    private const int MaxStackDlWordLength = 48;
    private const float CrossHandTranspositionCost = 0.28f;
    private const float SameHandTranspositionCost = 0.45f;

    private readonly MorphologyAgreementProfile _profile;

    public UkMorphologicalContextScorer(MorphologyAgreementProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
    }

    public IMorphologicalAgreementContext BuildContext(
        AnalyzedDocument document,
        Sentence? sentence,
        Token targetToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(targetToken);

        if (document.Annotations.TryGetLayer<IUkSyntacticChunkLayer>(out IUkSyntacticChunkLayer? syntacticLayer) &&
            syntacticLayer.TryGetTokenConstraint(targetToken.DocumentIndex, out UkrainianAgreementContext chunkContext) &&
            !chunkContext.IsUnconstrained)
        {
            return chunkContext;
        }

        document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphologyLayer);
        return BuildContext(sentence, targetToken, morphologyLayer);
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

        UkrainianAgreementContext leftContext = BuildLeftNeighborContext(prevToken, morphologyLayer);
        UkrainianAgreementContext rightContext = BuildRightNeighborContext(nextToken, morphologyLayer);

        if (!leftContext.IsUnconstrained && !rightContext.IsUnconstrained)
            return CombineBidirectionalContexts(leftContext, rightContext);

        return !leftContext.IsUnconstrained ? leftContext : rightContext;
    }

    public IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> ExpandCandidates(
        IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> initialCandidates,
        IMorphologicalAgreementContext context,
        IMorphologicalLexicon<UkMorphologyTag> lexicon) =>
        ExpandCandidates(ReadOnlySpan<char>.Empty, initialCandidates, context, lexicon, penaltyMatrix: null);

    public IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> ExpandCandidates(
        ReadOnlySpan<char> typedNormalizedWord,
        IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> initialCandidates,
        IMorphologicalAgreementContext context,
        IMorphologicalLexicon<UkMorphologyTag> lexicon,
        SafePenaltyMatrix? penaltyMatrix = null)
    {
        if (context is not UkrainianAgreementContext ukContext || ukContext.IsUnconstrained || initialCandidates.Count == 0)
            return initialCandidates;

        var expanded = new Dictionary<string, CorrectionCandidate<UkMorphologyTag>>(StringComparer.Ordinal);
        for (int i = 0; i < initialCandidates.Count; i++)
            expanded[initialCandidates[i].Word] = initialCandidates[i];

        string? normalizedTyped = null;
        if (!typedNormalizedWord.IsEmpty && penaltyMatrix is not null)
            normalizedTyped = UkrainianWordNormalizer.NormalizeForLexicon(typedNormalizedWord.ToString());

        var processedLemmas = new HashSet<string>(StringComparer.Ordinal);
        int topCandidatesToExpand = Math.Min(initialCandidates.Count, MaxSeedCandidatesToExpand);

        for (int i = 0; i < topCandidatesToExpand; i++)
        {
            CorrectionCandidate<UkMorphologyTag> seed = initialCandidates[i];
            if (string.Equals(seed.Source, "SymSpell.Split", StringComparison.Ordinal))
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

            for (int a = 0; a < analyses.Count; a++)
            {
                MorphologicalEntry analysis = analyses[a];
                if (!processedLemmas.Add(analysis.Lemma))
                    continue;

                IReadOnlyList<WordForm<UkMorphologyTag>> allForms = lexicon.GetAllForms(analysis.Lemma);
                int addedForLemma = 0;

                for (int f = 0; f < allForms.Count; f++)
                {
                    if (addedForLemma >= _profile.MaxExpandedFormsPerLemma)
                        break;

                    WordForm<UkMorphologyTag> form = allForms[f];
                    PackedUkTag packedForm = MorphBitmaskCodec.Pack(form.Tag);

                    if (packedForm.IsBadOrVulgar || packedForm.IsNonStandard)
                        continue;

                    if (ukContext.ExpectedPos.HasValue && packedForm.Pos != ukContext.ExpectedPos.Value)
                        continue;

                    if (!MatchesBitmaskExpectation(packedForm, form.Form.AsSpan(), ukContext))
                        continue;

                    bool isSameWord = string.Equals(form.Form, seed.Word, StringComparison.Ordinal);
                    int extraDiff = ComputeTailDifference(seed.Word.AsSpan(), form.Form.AsSpan());
                    float fallbackCost = seed.EditDistance + (isSameWord ? 0f : 0.35f + (0.12f * Math.Max(0, extraDiff - 1)));

                    float calibratedEditCost = fallbackCost;
                    if (normalizedTyped is not null && penaltyMatrix is not null)
                    {
                        float exactDl = ComputeWeightedDamerauLevenshtein(
                            normalizedTyped.AsSpan(),
                            form.Form.AsSpan(),
                            penaltyMatrix);
                        calibratedEditCost = Math.Min(fallbackCost, exactDl);
                    }

                    if (expanded.TryGetValue(form.Form, out CorrectionCandidate<UkMorphologyTag> existing) &&
                        existing.EditDistance <= calibratedEditCost + 1e-4f)
                    {
                        continue;
                    }

                    byte formFreq = lexicon.TryGetFrequencyAndTags(form.Form.AsSpan(), out byte actualFreq, out _)
                        ? actualFreq
                        : seed.Frequency;

                    float expandedConfidence = isSameWord ? seed.HeuristicConfidence : 0f;
                    float baseScore = calibratedEditCost - (formFreq * 0.025f);

                    expanded[form.Form] = new CorrectionCandidate<UkMorphologyTag>(
                        form.Form,
                        calibratedEditCost,
                        formFreq,
                        baseScore,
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
            float penalty = ComputeSingleTagFeaturePenalty(candidate.Tagsets[i].Features);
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

    private UkrainianAgreementContext BuildLeftNeighborContext(Token? prevToken, IMorphologyLayer morphologyLayer)
    {
        if (prevToken is not { Kind: TokenKind.Word })
            return UkrainianAgreementContext.Unconstrained;

        string prevNorm = UkrainianWordNormalizer.NormalizeForLexicon(prevToken.NormalizedText);
        if (_profile.InfinitiveGoverningPredicates.Contains(prevNorm))
            return new UkrainianAgreementContext(expectedPos: PartOfSpeech.Verb, requiresInfinitive: true);

        if (_profile.PersonalPronouns.TryGetValue(prevNorm, out PronounSubjectInfo? pronInfo))
        {
            return new UkrainianAgreementContext(
                expectedPos: PartOfSpeech.Verb,
                expectedGenderMask: pronInfo.Number == GrammarNumber.Plural ? GenderMask.None : MorphBitmaskCodec.ToGenderMask(pronInfo.Gender),
                expectedNumberMask: MorphBitmaskCodec.ToNumberMask(pronInfo.Number),
                expectedPersonMask: MorphBitmaskCodec.ToPersonMask(pronInfo.Person));
        }

        IReadOnlyList<MorphologicalEntry> prevCandidates = morphologyLayer.GetCandidates(prevToken.DocumentIndex);
        if (!TryGetResolvedTag(morphologyLayer, prevToken, out UkMorphologyTag? prevTag) || prevTag is null)
            return UkrainianAgreementContext.Unconstrained;

        if (prevTag.PartOfSpeech == PartOfSpeech.Preposition &&
            _profile.PrepositionCases.TryGetValue(prevNorm, out GrammarCase[]? reqCases))
        {
            return new UkrainianAgreementContext(expectedCases: reqCases);
        }

        if (prevTag.PartOfSpeech == PartOfSpeech.Numeral &&
            _profile.NumeralAgreements.TryGetValue(prevNorm, out NumeralExpectation? numExp))
        {
            return new UkrainianAgreementContext(
                expectedPos: numExp.ExpectedPos,
                expectedCases: numExp.Cases,
                expectedGenderMask: MorphBitmaskCodec.ToGenderMask(numExp.EffectiveAllowedGenders),
                expectedNumber: numExp.Number);
        }

        if (prevTag.PartOfSpeech == PartOfSpeech.Adjective)
        {
            if (AllCandidatesMatchPos(prevCandidates, PartOfSpeech.Adjective))
            {
                (CaseMask cases, GenderMask genders, NumberMask numbers, AnimacyMask animacy) =
                    AggregateNominalMasks(prevCandidates, PartOfSpeech.Adjective);

                return new UkrainianAgreementContext(
                    expectedPos: PartOfSpeech.Noun,
                    expectedCaseMask: cases,
                    expectedGenderMask: numbers == NumberMask.Plural ? GenderMask.None : genders,
                    expectedNumberMask: numbers,
                    expectedAnimacyMask: animacy);
            }

            if (AllCandidatesAreAdjectiveOrNoun(prevCandidates))
            {
                (CaseMask cases, GenderMask genders, NumberMask numbers, AnimacyMask animacy) =
                    AggregateNominalMasks(prevCandidates, PartOfSpeech.Adjective);

                return new UkrainianAgreementContext(
                    expectedPos: null,
                    expectedCaseMask: cases,
                    expectedGenderMask: numbers == NumberMask.Plural ? GenderMask.None : genders,
                    expectedNumberMask: numbers,
                    expectedAnimacyMask: animacy);
            }
        }

        if (prevTag.PartOfSpeech is PartOfSpeech.Noun or PartOfSpeech.Pronoun &&
            prevTag.Case == GrammarCase.Nominative &&
            AllCandidatesAreNominal(prevToken, prevCandidates))
        {
            return new UkrainianAgreementContext(
                expectedPos: PartOfSpeech.Verb,
                expectedGender: prevTag.Number == GrammarNumber.Plural ? null : prevTag.Gender,
                expectedNumber: prevTag.Number != GrammarNumber.None ? prevTag.Number : null,
                expectedPerson: GrammarPerson.Third);
        }

        return UkrainianAgreementContext.Unconstrained;
    }

    private UkrainianAgreementContext BuildRightNeighborContext(Token? nextToken, IMorphologyLayer morphologyLayer)
    {
        if (nextToken is not { Kind: TokenKind.Word })
            return UkrainianAgreementContext.Unconstrained;

        IReadOnlyList<MorphologicalEntry> nextCandidates = morphologyLayer.GetCandidates(nextToken.DocumentIndex);
        if (nextCandidates.Count == 0 || !AllCandidatesAreNominal(nextToken, nextCandidates))
            return UkrainianAgreementContext.Unconstrained;

        (CaseMask cases, GenderMask genders, NumberMask numbers, AnimacyMask animacy) =
            AggregateNominalMasks(nextCandidates, expectedNominal: null);

        return new UkrainianAgreementContext(
            expectedPos: PartOfSpeech.Adjective,
            expectedCaseMask: cases,
            expectedGenderMask: numbers == NumberMask.Plural ? GenderMask.None : genders,
            expectedNumberMask: numbers,
            expectedAnimacyMask: animacy);
    }

    private static UkrainianAgreementContext CombineBidirectionalContexts(
        UkrainianAgreementContext left,
        UkrainianAgreementContext right)
    {
        // Preposition (left: cases only, no hard POS) + Following Noun (right: Adj + Case/Gender/Number/Animacy)
        // E.g. "у [свому] листі" -> Adj + Loc + Masc + Sg!
        if (!left.ExpectedPos.HasValue &&
            left.ExpectedCaseMask != CaseMask.None &&
            right.ExpectedPos == PartOfSpeech.Adjective)
        {
            CaseMask intersectedCases = left.ExpectedCaseMask & right.ExpectedCaseMask;
            return new UkrainianAgreementContext(
                expectedPos: PartOfSpeech.Adjective,
                expectedCaseMask: intersectedCases != CaseMask.None ? intersectedCases : left.ExpectedCaseMask,
                expectedGenderMask: right.ExpectedGenderMask,
                expectedNumberMask: right.ExpectedNumberMask,
                expectedAnimacyMask: right.ExpectedAnimacyMask);
        }

        return left;
    }

    private float ScoreSingleTag(UkMorphologyTag tag, UkrainianAgreementContext context)
    {
        float score = 0f;
        PackedUkTag packed = MorphBitmaskCodec.Pack(tag);

        if (context.ExpectedPos.HasValue)
        {
            if (tag.PartOfSpeech != context.ExpectedPos.Value)
                return _profile.PosMismatchPenalty;
        }
        else if (tag.PartOfSpeech is PartOfSpeech.Adverb or PartOfSpeech.Conjunction or PartOfSpeech.Particle or PartOfSpeech.Preposition or PartOfSpeech.Verb)
        {
            return 0f;
        }

        if (context.RequiresInfinitive && tag.PartOfSpeech == PartOfSpeech.Verb)
            score += packed.IsInfinitive ? _profile.InfinitiveMatchBonus : _profile.InfinitiveMismatchPenalty;

        if (context.ExpectedCaseMask != CaseMask.None)
        {
            if (tag.Case is GrammarCase.None or GrammarCase.Uninflected)
                score += _profile.UninflectedPenalty;
            else if ((packed.Cases & context.ExpectedCaseMask) != CaseMask.None)
                score += _profile.CaseMatchBonus;
            else
                score += _profile.CaseMismatchPenalty;
        }

        if (context.ExpectedGenderMask != GenderMask.None && packed.Gender != GenderMask.None)
        {
            score += (packed.Gender & context.ExpectedGenderMask) != GenderMask.None
                ? _profile.GenderMatchBonus
                : _profile.GenderMismatchPenalty;
        }

        if (context.ExpectedNumberMask != NumberMask.None && packed.Number != NumberMask.None)
        {
            score += (packed.Number & context.ExpectedNumberMask) != NumberMask.None
                ? _profile.NumberMatchBonus
                : _profile.NumberMismatchPenalty;
        }

        if (context.ExpectedAnimacyMask != AnimacyMask.None &&
            packed.Animacy != AnimacyMask.None &&
            (context.ExpectedCaseMask & CaseMask.Accusative) != CaseMask.None)
        {
            score += MorphBitmaskCodec.AnimacyMatches(packed.Animacy, context.ExpectedAnimacyMask)
                ? _profile.AnimacyMatchBonus
                : _profile.AnimacyMismatchPenalty;
        }

        if (context.ExpectedPersonMask != PersonMask.None &&
            packed.Person != PersonMask.None &&
            packed.Tense is TenseMask.Present or TenseMask.Future)
        {
            score += (packed.Person & context.ExpectedPersonMask) != PersonMask.None
                ? _profile.PersonMatchBonus
                : _profile.PersonMismatchPenalty;
        }

        if (context.ExpectedTenseMask != TenseMask.None && packed.Tense != TenseMask.None)
            score += (packed.Tense & context.ExpectedTenseMask) != TenseMask.None ? 0.10f : -0.15f;

        return score;
    }

    private static bool MatchesBitmaskExpectation(
        PackedUkTag packed,
        ReadOnlySpan<char> formWord,
        UkrainianAgreementContext context)
    {
        if (context.RequiresInfinitive)
            return packed.IsInfinitive && MorphBitmaskCodec.IsStandardInfinitiveForm(formWord);

        if (context.ExpectedCaseMask != CaseMask.None &&
            !packed.IsUninflected &&
            (packed.Cases & context.ExpectedCaseMask) == CaseMask.None)
        {
            return false;
        }

        if (context.ExpectedNumberMask != NumberMask.None &&
            packed.Number != NumberMask.None &&
            (packed.Number & context.ExpectedNumberMask) == NumberMask.None)
        {
            return false;
        }

        if (context.ExpectedGenderMask != GenderMask.None &&
            context.ExpectedNumberMask != NumberMask.Plural &&
            packed.Gender != GenderMask.None &&
            (packed.Gender & context.ExpectedGenderMask) == GenderMask.None)
        {
            return false;
        }

        if (context.ExpectedAnimacyMask != AnimacyMask.None &&
            (context.ExpectedCaseMask & CaseMask.Accusative) != CaseMask.None &&
            !MorphBitmaskCodec.AnimacyMatches(packed.Animacy, context.ExpectedAnimacyMask))
        {
            return false;
        }

        if (context.ExpectedPersonMask != PersonMask.None &&
            packed.Person != PersonMask.None &&
            packed.Tense is TenseMask.Present or TenseMask.Future &&
            (packed.Person & context.ExpectedPersonMask) == PersonMask.None)
        {
            return false;
        }

        return true;
    }

    private static float ComputeWeightedDamerauLevenshtein(
        ReadOnlySpan<char> typed,
        ReadOnlySpan<char> candidate,
        SafePenaltyMatrix penaltyMatrix)
    {
        int n = typed.Length;
        int m = candidate.Length;
        if (n == 0)
            return m * 0.55f;
        if (m == 0)
            return n * 0.95f;

        if (n > MaxStackDlWordLength || m > MaxStackDlWordLength)
            return ComputeTailDifference(typed, candidate) * 0.50f;

        int stride = m + 1;
        Span<float> prevPrev = stackalloc float[stride];
        Span<float> prev = stackalloc float[stride];
        Span<float> curr = stackalloc float[stride];

        prev[0] = 0f;
        for (int j = 1; j <= m; j++)
            prev[j] = prev[j - 1] + (penaltyMatrix.GetInsertionCost(candidate[j - 1]) * penaltyMatrix.GetPositionalMultiplier(j - 1, m));

        for (int i = 1; i <= n; i++)
        {
            char tChar = typed[i - 1];
            float tMult = penaltyMatrix.GetPositionalMultiplier(i - 1, n);
            curr[0] = prev[0] + (penaltyMatrix.GetDeletionCost(tChar) * tMult);

            for (int j = 1; j <= m; j++)
            {
                char cChar = candidate[j - 1];
                float delCost = prev[j] + (penaltyMatrix.GetDeletionCost(tChar) * tMult);
                float insCost = curr[j - 1] + (penaltyMatrix.GetInsertionCost(cChar) * tMult);
                float subCost = prev[j - 1] + (penaltyMatrix.GetSubstitutionCost(tChar, cChar) * tMult);

                float best = delCost < insCost ? delCost : insCost;
                if (subCost < best)
                    best = subCost;

                if (i > 1 && j > 1 && tChar == candidate[j - 2] && typed[i - 2] == cChar)
                {
                    float baseTransp = penaltyMatrix.IsCrossHand(tChar, cChar)
                        ? CrossHandTranspositionCost
                        : SameHandTranspositionCost;
                    float transpCost = prevPrev[j - 2] + (baseTransp * tMult);
                    if (transpCost < best)
                        best = transpCost;
                }

                curr[j] = best;
            }

            curr.CopyTo(prevPrev);
            Span<float> swap = prevPrev;
            prevPrev = prev;
            prev = curr;
            curr = swap;
        }

        return prev[m];
    }

    private static float ComputeSingleTagFeaturePenalty(GrammarFeatures features)
    {
        if ((features & (GrammarFeatures.Bad | GrammarFeatures.Vulgar | GrammarFeatures.Obscene)) != 0)
            return 0.85f;

        if ((features & (GrammarFeatures.Archaic | GrammarFeatures.Slang | GrammarFeatures.Substandard)) != 0)
            return 0.50f;

        if ((features & GrammarFeatures.Alternative) != 0)
            return 0.45f;

        if ((features & (GrammarFeatures.Rare | GrammarFeatures.Colloquial | GrammarFeatures.Variant)) != 0)
            return 0.25f;

        if ((features & GrammarFeatures.Orthography92) != 0)
            return 0.15f;

        return 0f;
    }

    private static (CaseMask Cases, GenderMask Genders, NumberMask Numbers, AnimacyMask Animacy) AggregateNominalMasks(
        IReadOnlyList<MorphologicalEntry> entries,
        PartOfSpeech? expectedNominal)
    {
        CaseMask cases = CaseMask.None;
        GenderMask genders = GenderMask.None;
        NumberMask numbers = NumberMask.None;
        AnimacyMask animacy = AnimacyMask.None;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag tag)
                continue;

            if (expectedNominal.HasValue && tag.PartOfSpeech != expectedNominal.Value)
                continue;

            PackedUkTag packed = MorphBitmaskCodec.Pack(tag);
            cases |= packed.Cases;
            genders |= packed.Gender;
            numbers |= packed.Number;
            animacy |= packed.Animacy;
        }

        return (cases, genders, numbers, animacy);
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

    private bool AllCandidatesAreNominal(Token token, IReadOnlyList<MorphologicalEntry> entries)
    {
        if (entries.Count == 0)
            return false;

        string norm = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
        if (_profile.PronounForms.Contains(norm))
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

    private static bool TryGetResolvedTag(
        IMorphologyLayer layer,
        Token token,
        out UkMorphologyTag? tag)
    {
        tag = layer.GetResolved(token.DocumentIndex)?.Tag as UkMorphologyTag;
        return tag is not null;
    }
}
