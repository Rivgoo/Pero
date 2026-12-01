using System.Collections.Frozen;
using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Spelling.Context;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Morphosyntax;

/// <summary>
/// Bounded bidirectional AC-3 bitmask constraint propagator operating over shallow Ukrainian
/// constituent chunks (PP, NumP, NP, VP). Narrowing strictly preserves the soft-fallback invariant
/// (never emptying a token's domain), performs deterministic quality-tier tie-breaking, derives
/// unified bidirectional spell-check constraints for OOV slots, and emits attributed
/// <see cref="AgreementConflict"/> records for post-spelling grammatical validation.
/// </summary>
public sealed class Ac3MorphologicalDisambiguator
{
    private const int MaxAc3Iterations = 2;

    private static readonly string[] _participleLemmaSuffixes =
    [
        "ений", "єний", "аний", "яний", "оний",
        "итий", "утий", "ютий", "отий",
        "учий", "ючий", "ачий", "ячий"
    ];

    private readonly MorphologyAgreementProfile _profile;
    private readonly IMorphologicalLexicon<UkMorphologyTag> _lexicon;

    public Ac3MorphologicalDisambiguator(
        MorphologyAgreementProfile profile,
        IMorphologicalLexicon<UkMorphologyTag> lexicon)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(lexicon);

        _profile = profile;
        _lexicon = lexicon;
    }

    public IReadOnlyList<AgreementConflict> DisambiguateSentence(
        Sentence sentence,
        IReadOnlyList<SyntacticChunk> chunks,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        MorphologicalEntry?[] resolvedByToken,
        bool[] knownMask,
        Dictionary<int, UkrainianAgreementContext> constraintsByToken)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(chunks);
        ArgumentNullException.ThrowIfNull(candidatesByToken);
        ArgumentNullException.ThrowIfNull(packedByToken);
        ArgumentNullException.ThrowIfNull(resolvedByToken);
        ArgumentNullException.ThrowIfNull(knownMask);
        ArgumentNullException.ThrowIfNull(constraintsByToken);

        var conflicts = new List<AgreementConflict>();

        if (chunks.Count > 0)
        {
            Span<bool> hadNominativeBeforeAc3 = sentence.Tokens.Count <= 256
                ? stackalloc bool[sentence.Tokens.Count]
                : new bool[sentence.Tokens.Count];

            for (int i = 0; i < sentence.Tokens.Count; i++)
            {
                Token tok = sentence.Tokens[i];
                if (tok.Kind == TokenKind.Word &&
                    (uint)tok.DocumentIndex < (uint)packedByToken.Length &&
                    packedByToken[tok.DocumentIndex] is { Length: > 0 } origTags &&
                    HasAnyCase(origTags, CaseMask.Nominative))
                {
                    hadNominativeBeforeAc3[i] = true;
                }
            }

            RunBidirectionalAc3(sentence, chunks, candidatesByToken, packedByToken, knownMask);

            for (int c = 0; c < chunks.Count; c++)
            {
                SyntacticChunk chunk = chunks[c];
                PopulateBidirectionalConstraints(sentence, chunk, packedByToken, knownMask, constraintsByToken);

                if (!chunk.ContainsOovSlot)
                    DetectChunkConflicts(sentence, chunk, candidatesByToken, packedByToken, knownMask, hadNominativeBeforeAc3, conflicts);
            }
        }

        for (int i = 0; i < sentence.Tokens.Count; i++)
        {
            Token tok = sentence.Tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            int docIdx = tok.DocumentIndex;
            IReadOnlyList<MorphologicalEntry>? entries = candidatesByToken[docIdx];
            if (entries is null || entries.Count == 0)
                continue;

            resolvedByToken[docIdx] = SelectBestResolvedEntry(entries, packedByToken[docIdx]);
        }

        return conflicts;
    }

    private void RunBidirectionalAc3(
        Sentence sentence,
        IReadOnlyList<SyntacticChunk> chunks,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        bool[] knownMask)
    {
        for (int iter = 0; iter < MaxAc3Iterations; iter++)
        {
            bool changed = false;

            for (int c = 0; c < chunks.Count; c++)
            {
                SyntacticChunk chunk = chunks[c];

                if (chunk.Kind == SyntacticChunkKind.PrepositionalPhrase && chunk.GoverningCaseMask != CaseMask.None)
                {
                    for (int m = 0; m < chunk.ModifierTokenDocIndices.Count; m++)
                    {
                        int modIdx = chunk.ModifierTokenDocIndices[m];
                        if (IsKnown(knownMask, modIdx) &&
                            NarrowByCaseMask(modIdx, chunk.GoverningCaseMask, candidatesByToken, packedByToken))
                        {
                            changed = true;
                        }
                    }

                    if (chunk.HeadTokenDocIndex >= 0 &&
                        IsKnown(knownMask, chunk.HeadTokenDocIndex) &&
                        NarrowByCaseMask(chunk.HeadTokenDocIndex, chunk.GoverningCaseMask, candidatesByToken, packedByToken))
                    {
                        changed = true;
                    }
                }

                if (chunk.Kind == SyntacticChunkKind.NumeralPhrase && chunk.HeadTokenDocIndex >= 0)
                {
                    Token? numTok = TryGetSentenceToken(sentence, chunk.GovernorTokenDocIndex);
                    if (numTok is not null)
                    {
                        string numNorm = UkrainianWordNormalizer.NormalizeForLexicon(numTok.NormalizedText);
                        if (_profile.NumeralAgreements.TryGetValue(numNorm, out NumeralExpectation? exp) &&
                            IsKnown(knownMask, chunk.HeadTokenDocIndex))
                        {
                            CaseMask numCases = MorphBitmaskCodec.ToCaseMask(exp.Cases);
                            NumberMask numNumber = MorphBitmaskCodec.ToNumberMask(exp.Number);
                            if (NarrowByNumeral(chunk.HeadTokenDocIndex, numCases, numNumber, candidatesByToken, packedByToken))
                                changed = true;
                        }
                    }
                }

                if (chunk.Kind is SyntacticChunkKind.PrepositionalPhrase or SyntacticChunkKind.NounPhrase or SyntacticChunkKind.NumeralPhrase &&
                    chunk.HeadTokenDocIndex >= 0 &&
                    IsKnown(knownMask, chunk.HeadTokenDocIndex) &&
                    chunk.ModifierTokenDocIndices.Count > 0)
                {
                    int headIdx = chunk.HeadTokenDocIndex;

                    for (int m = 0; m < chunk.ModifierTokenDocIndices.Count; m++)
                    {
                        int modIdx = chunk.ModifierTokenDocIndices[m];
                        if (!IsKnown(knownMask, modIdx))
                            continue;

                        if (NarrowModifiersAgainstHead(modIdx, headIdx, candidatesByToken, packedByToken))
                            changed = true;

                        if (NarrowHeadAgainstModifier(headIdx, modIdx, candidatesByToken, packedByToken))
                            changed = true;
                    }

                    for (int m = 0; m < chunk.ModifierTokenDocIndices.Count - 1; m++)
                    {
                        int leftMod = chunk.ModifierTokenDocIndices[m];
                        int rightMod = chunk.ModifierTokenDocIndices[m + 1];
                        if (!IsKnown(knownMask, leftMod) || !IsKnown(knownMask, rightMod))
                            continue;

                        if (NarrowAdjectiveAgainstAdjective(leftMod, rightMod, candidatesByToken, packedByToken))
                            changed = true;

                        if (NarrowAdjectiveAgainstAdjective(rightMod, leftMod, candidatesByToken, packedByToken))
                            changed = true;
                    }
                }
            }

            if (!changed)
                break;
        }
    }

    private void PopulateBidirectionalConstraints(
        Sentence sentence,
        SyntacticChunk chunk,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        Dictionary<int, UkrainianAgreementContext> constraintsByToken)
    {
        if (!chunk.ContainsOovSlot || chunk.OovTokenDocIndex < 0)
            return;

        int oovIdx = chunk.OovTokenDocIndex;

        switch (chunk.Kind)
        {
            case SyntacticChunkKind.PrepositionalPhrase:
                BuildPrepositionalOovConstraint(chunk, oovIdx, packedByToken, knownMask, constraintsByToken);
                break;

            case SyntacticChunkKind.NumeralPhrase:
                BuildNumeralOovConstraint(sentence, chunk, oovIdx, packedByToken, knownMask, constraintsByToken);
                break;

            case SyntacticChunkKind.NounPhrase:
                BuildNounPhraseOovConstraint(chunk, oovIdx, packedByToken, knownMask, constraintsByToken);
                break;

            case SyntacticChunkKind.VerbPhrase:
                BuildVerbPhraseOovConstraint(sentence, chunk, oovIdx, packedByToken, knownMask, constraintsByToken);
                break;
        }
    }

    private static void BuildPrepositionalOovConstraint(
        SyntacticChunk chunk,
        int oovIdx,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        Dictionary<int, UkrainianAgreementContext> constraintsByToken)
    {
        CaseMask cases = chunk.GoverningCaseMask;
        GenderMask genders = GenderMask.None;
        NumberMask numbers = NumberMask.None;
        AnimacyMask animacy = AnimacyMask.None;
        PartOfSpeech? expectedPos = null;

        bool oovIsHead = oovIdx == chunk.HeadTokenDocIndex;
        if (oovIsHead)
        {
            for (int m = 0; m < chunk.ModifierTokenDocIndices.Count; m++)
            {
                int modIdx = chunk.ModifierTokenDocIndices[m];
                if (modIdx == oovIdx || !IsKnown(knownMask, modIdx))
                    continue;

                AggregatedNominal modAgg = AggregateNominal(packedByToken[modIdx], PartOfSpeech.Adjective);
                if (modAgg.Cases != CaseMask.None)
                {
                    CaseMask intersected = cases & modAgg.Cases;
                    if (intersected != CaseMask.None)
                        cases = intersected;
                }

                if (modAgg.Numbers != NumberMask.None)
                    numbers = numbers == NumberMask.None ? modAgg.Numbers : IntersectOrKeep(numbers, modAgg.Numbers);

                if (modAgg.Genders != GenderMask.None && numbers != NumberMask.Plural)
                    genders = genders == GenderMask.None ? modAgg.Genders : IntersectOrKeep(genders, modAgg.Genders);

                if (modAgg.Animacy != AnimacyMask.None)
                    animacy = animacy == AnimacyMask.None ? modAgg.Animacy : IntersectOrKeep(animacy, modAgg.Animacy);

                if (IsStrictlyPos(packedByToken[modIdx], PartOfSpeech.Adjective))
                    expectedPos = PartOfSpeech.Noun;
            }
        }
        else if (chunk.HeadTokenDocIndex >= 0 && IsKnown(knownMask, chunk.HeadTokenDocIndex))
        {
            AggregatedNominal headAgg = AggregateNominal(packedByToken[chunk.HeadTokenDocIndex], PartOfSpeech.Noun);
            if (headAgg.Cases != CaseMask.None)
            {
                CaseMask intersected = cases & headAgg.Cases;
                if (intersected != CaseMask.None)
                    cases = intersected;
            }

            genders = headAgg.Numbers == NumberMask.Plural ? GenderMask.None : headAgg.Genders;
            numbers = headAgg.Numbers;
            animacy = headAgg.Animacy;
            expectedPos = PartOfSpeech.Adjective;
        }

        constraintsByToken[oovIdx] = new UkrainianAgreementContext(
            expectedPos: expectedPos,
            expectedCaseMask: cases,
            expectedGenderMask: genders,
            expectedNumberMask: numbers,
            expectedAnimacyMask: animacy);
    }

    private void BuildNumeralOovConstraint(
        Sentence sentence,
        SyntacticChunk chunk,
        int oovIdx,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        Dictionary<int, UkrainianAgreementContext> constraintsByToken)
    {
        Token? numTok = TryGetSentenceToken(sentence, chunk.GovernorTokenDocIndex);
        if (numTok is null)
            return;

        string numNorm = UkrainianWordNormalizer.NormalizeForLexicon(numTok.NormalizedText);
        if (!_profile.NumeralAgreements.TryGetValue(numNorm, out NumeralExpectation? exp))
            return;

        CaseMask cases = MorphBitmaskCodec.ToCaseMask(exp.Cases);
        NumberMask numbers = MorphBitmaskCodec.ToNumberMask(exp.Number);
        GenderMask genders = MorphBitmaskCodec.ToGenderMask(exp.EffectiveAllowedGenders);
        PartOfSpeech expectedPos = oovIdx == chunk.HeadTokenDocIndex ? exp.ExpectedPos : PartOfSpeech.Adjective;

        if (oovIdx == chunk.HeadTokenDocIndex)
        {
            for (int m = 0; m < chunk.ModifierTokenDocIndices.Count; m++)
            {
                int modIdx = chunk.ModifierTokenDocIndices[m];
                if (modIdx == oovIdx || !IsKnown(knownMask, modIdx))
                    continue;

                AggregatedNominal modAgg = AggregateNominal(packedByToken[modIdx], PartOfSpeech.Adjective);
                if (modAgg.Cases != CaseMask.None && !exp.IsPaucal)
                {
                    CaseMask inter = cases & modAgg.Cases;
                    if (inter != CaseMask.None)
                        cases = inter;
                }

                if (modAgg.Genders != GenderMask.None && numbers == NumberMask.Singular)
                    genders = genders == GenderMask.None ? modAgg.Genders : IntersectOrKeep(genders, modAgg.Genders);
            }
        }
        else if (chunk.HeadTokenDocIndex >= 0 && IsKnown(knownMask, chunk.HeadTokenDocIndex))
        {
            AggregatedNominal headAgg = AggregateNominal(packedByToken[chunk.HeadTokenDocIndex], PartOfSpeech.Noun);
            if (headAgg.Cases != CaseMask.None)
                cases = exp.IsPaucal ? (cases | CaseMask.Genitive) : headAgg.Cases;

            numbers = headAgg.Numbers != NumberMask.None ? headAgg.Numbers : numbers;
            genders = numbers == NumberMask.Plural ? GenderMask.None : headAgg.Genders;
        }

        constraintsByToken[oovIdx] = new UkrainianAgreementContext(
            expectedPos: expectedPos,
            expectedCaseMask: cases,
            expectedGenderMask: numbers == NumberMask.Plural ? GenderMask.None : genders,
            expectedNumberMask: numbers);
    }

    private static void BuildNounPhraseOovConstraint(
        SyntacticChunk chunk,
        int oovIdx,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        Dictionary<int, UkrainianAgreementContext> constraintsByToken)
    {
        if (oovIdx == chunk.HeadTokenDocIndex)
        {
            CaseMask cases = CaseMask.None;
            GenderMask genders = GenderMask.None;
            NumberMask numbers = NumberMask.None;
            AnimacyMask animacy = AnimacyMask.None;
            bool strictAdj = false;

            for (int m = 0; m < chunk.ModifierTokenDocIndices.Count; m++)
            {
                int modIdx = chunk.ModifierTokenDocIndices[m];
                if (modIdx == oovIdx || !IsKnown(knownMask, modIdx))
                    continue;

                AggregatedNominal modAgg = AggregateNominal(packedByToken[modIdx], PartOfSpeech.Adjective);
                cases = cases == CaseMask.None ? modAgg.Cases : IntersectOrKeep(cases, modAgg.Cases);
                numbers = numbers == NumberMask.None ? modAgg.Numbers : IntersectOrKeep(numbers, modAgg.Numbers);
                genders = genders == GenderMask.None ? modAgg.Genders : IntersectOrKeep(genders, modAgg.Genders);
                animacy = animacy == AnimacyMask.None ? modAgg.Animacy : IntersectOrKeep(animacy, modAgg.Animacy);

                if (IsStrictlyPos(packedByToken[modIdx], PartOfSpeech.Adjective))
                    strictAdj = true;
            }

            if (cases != CaseMask.None || genders != GenderMask.None || numbers != NumberMask.None)
            {
                constraintsByToken[oovIdx] = new UkrainianAgreementContext(
                    expectedPos: strictAdj ? PartOfSpeech.Noun : null,
                    expectedCaseMask: cases,
                    expectedGenderMask: numbers == NumberMask.Plural ? GenderMask.None : genders,
                    expectedNumberMask: numbers,
                    expectedAnimacyMask: animacy);
            }

            return;
        }

        if (chunk.HeadTokenDocIndex >= 0 && IsKnown(knownMask, chunk.HeadTokenDocIndex))
        {
            AggregatedNominal headAgg = AggregateNominal(packedByToken[chunk.HeadTokenDocIndex], PartOfSpeech.Noun);
            constraintsByToken[oovIdx] = new UkrainianAgreementContext(
                expectedPos: PartOfSpeech.Adjective,
                expectedCaseMask: headAgg.Cases,
                expectedGenderMask: headAgg.Numbers == NumberMask.Plural ? GenderMask.None : headAgg.Genders,
                expectedNumberMask: headAgg.Numbers,
                expectedAnimacyMask: headAgg.Animacy);
        }
    }

    private void BuildVerbPhraseOovConstraint(
        Sentence sentence,
        SyntacticChunk chunk,
        int oovIdx,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        Dictionary<int, UkrainianAgreementContext> constraintsByToken)
    {
        Token? govTok = TryGetSentenceToken(sentence, chunk.GovernorTokenDocIndex);
        if (govTok is null)
            return;

        string govNorm = UkrainianWordNormalizer.NormalizeForLexicon(govTok.NormalizedText);
        if (_profile.InfinitiveGoverningPredicates.Contains(govNorm))
        {
            constraintsByToken[oovIdx] = new UkrainianAgreementContext(
                expectedPos: PartOfSpeech.Verb,
                requiresInfinitive: true);
            return;
        }

        if (_profile.PersonalPronouns.TryGetValue(govNorm, out PronounSubjectInfo? pronInfo))
        {
            constraintsByToken[oovIdx] = new UkrainianAgreementContext(
                expectedPos: PartOfSpeech.Verb,
                expectedGenderMask: pronInfo.Number == GrammarNumber.Plural ? GenderMask.None : MorphBitmaskCodec.ToGenderMask(pronInfo.Gender),
                expectedNumberMask: MorphBitmaskCodec.ToNumberMask(pronInfo.Number),
                expectedPersonMask: MorphBitmaskCodec.ToPersonMask(pronInfo.Person));
            return;
        }

        if (IsKnown(knownMask, chunk.GovernorTokenDocIndex))
        {
            AggregatedNominal subjAgg = AggregateNominal(packedByToken[chunk.GovernorTokenDocIndex], PartOfSpeech.Noun);
            constraintsByToken[oovIdx] = new UkrainianAgreementContext(
                expectedPos: PartOfSpeech.Verb,
                expectedGenderMask: subjAgg.Numbers == NumberMask.Plural ? GenderMask.None : subjAgg.Genders,
                expectedNumberMask: subjAgg.Numbers,
                expectedPersonMask: PersonMask.Third);
        }
    }

    private void DetectChunkConflicts(
        Sentence sentence,
        SyntacticChunk chunk,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        ReadOnlySpan<bool> hadNominativeBeforeAc3,
        List<AgreementConflict> conflicts)
    {
        switch (chunk.Kind)
        {
            case SyntacticChunkKind.PrepositionalPhrase:
                EvaluatePrepositionalPhraseConflicts(sentence, chunk, candidatesByToken, packedByToken, knownMask, hadNominativeBeforeAc3, conflicts);
                break;

            case SyntacticChunkKind.NumeralPhrase:
                EvaluateNumeralPhraseConflicts(sentence, chunk, candidatesByToken, packedByToken, knownMask, conflicts);
                break;

            case SyntacticChunkKind.NounPhrase:
                EvaluateNounPhraseConflicts(sentence, chunk, candidatesByToken, packedByToken, knownMask, CaseMask.None, isPaucalNumP: false, conflicts);
                break;

            case SyntacticChunkKind.VerbPhrase:
                EvaluateVerbPhraseConflicts(sentence, chunk, candidatesByToken, packedByToken, knownMask, conflicts);
                break;
        }
    }

    private void EvaluatePrepositionalPhraseConflicts(
        Sentence sentence,
        SyntacticChunk chunk,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        ReadOnlySpan<bool> hadNominativeBeforeAc3,
        List<AgreementConflict> conflicts)
    {
        Token? prepTok = TryGetSentenceToken(sentence, chunk.GovernorTokenDocIndex);
        Token? headTok = TryGetSentenceToken(sentence, chunk.HeadTokenDocIndex);
        if (prepTok is null || headTok is null || !IsKnown(knownMask, headTok.DocumentIndex))
            return;

        string prepNorm = UkrainianWordNormalizer.NormalizeForLexicon(prepTok.NormalizedText);
        string headNorm = UkrainianWordNormalizer.NormalizeForLexicon(headTok.NormalizedText);
        if (_profile.PronounForms.Contains(headNorm))
            return;

        PackedUkTag[] headTags = packedByToken[headTok.DocumentIndex];
        IReadOnlyList<MorphologicalEntry> headEntries = candidatesByToken[headTok.DocumentIndex];
        if (headTags.Length == 0 || headEntries.Count == 0 || HasAnyUninflectedOrAbbr(headTags))
            return;

        CaseMask prepCases = chunk.GoverningCaseMask;

        if (string.Equals(prepNorm, "о", StringComparison.Ordinal) && HasAnyCase(headTags, CaseMask.Vocative))
            return;

        bool headIsStrictNoun = IsStrictlyPos(headTags, PartOfSpeech.Noun);
        bool headSatisfiesPrep = headIsStrictNoun && AnySatisfiesPrepositionCase(headTags, prepCases);

        if (headIsStrictNoun && !headSatisfiesPrep)
        {
            CaseMask targetCase = ResolvePreferredPrepositionCase(prepCases, chunk.ModifierTokenDocIndices, packedByToken, knownMask);
            AggregatedNominal headAgg = AggregateNominal(headTags, PartOfSpeech.Noun);

            conflicts.Add(new AgreementConflict(
                ConflictRelationKind.PrepositionCase,
                SyntacticChunkKind.PrepositionalPhrase,
                prepTok.DocumentIndex,
                headTok.DocumentIndex,
                PartOfSpeech.Noun,
                targetCase,
                GenderMask.None,
                headAgg.Numbers,
                AnimacyMask.None,
                PersonMask.None,
                TenseMask.None,
                RequiresInfinitive: false));

            if (chunk.ModifierTokenDocIndices.Count > 0)
            {
                EvaluateModifiersAgainstExplicitTarget(
                    chunk,
                    headTok,
                    targetCase,
                    headAgg.Genders,
                    headAgg.Numbers,
                    headAgg.Animacy,
                    candidatesByToken,
                    packedByToken,
                    knownMask,
                    conflicts);
            }

            return;
        }

        if (headIsStrictNoun && chunk.ModifierTokenDocIndices.Count > 0)
        {
            int headLocalIdx = headTok.DocumentIndex - sentence.TokenStartIndex;
            bool headOriginallyHadNominative =
                ((uint)headLocalIdx < (uint)hadNominativeBeforeAc3.Length && hadNominativeBeforeAc3[headLocalIdx]) ||
                HasAnyCase(headTags, CaseMask.Nominative);

            bool headBlamedForObliqueMismatch = false;

            if (headOriginallyHadNominative)
            {
                for (int m = 0; m < chunk.ModifierTokenDocIndices.Count; m++)
                {
                    int modIdx = chunk.ModifierTokenDocIndices[m];
                    if (!IsKnown(knownMask, modIdx))
                        continue;

                    PackedUkTag[] modTags = packedByToken[modIdx];
                    if (!IsStrictlyPos(modTags, PartOfSpeech.Adjective))
                        continue;

                    if (AnyNominalPairAgrees(modTags, headTags))
                        continue;

                    CaseMask modObliqueMatchingPrep = ExtractMatchingObliqueCases(modTags, prepCases);
                    if (modObliqueMatchingPrep != CaseMask.None && GenderAndNumberAgree(modTags, headTags))
                    {
                        AggregatedNominal headAgg = AggregateNominal(headTags, PartOfSpeech.Noun);
                        conflicts.Add(new AgreementConflict(
                            ConflictRelationKind.PrepositionCase,
                            SyntacticChunkKind.PrepositionalPhrase,
                            prepTok.DocumentIndex,
                            headTok.DocumentIndex,
                            PartOfSpeech.Noun,
                            modObliqueMatchingPrep,
                            GenderMask.None,
                            headAgg.Numbers,
                            AnimacyMask.None,
                            PersonMask.None,
                            TenseMask.None,
                            RequiresInfinitive: false));

                        headBlamedForObliqueMismatch = true;
                        break;
                    }
                }
            }

            if (!headBlamedForObliqueMismatch)
                EvaluateNounPhraseConflicts(sentence, chunk, candidatesByToken, packedByToken, knownMask, prepCases, isPaucalNumP: false, conflicts);
        }
    }

    private void EvaluateNumeralPhraseConflicts(
        Sentence sentence,
        SyntacticChunk chunk,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        List<AgreementConflict> conflicts)
    {
        Token? numTok = TryGetSentenceToken(sentence, chunk.GovernorTokenDocIndex);
        Token? headTok = TryGetSentenceToken(sentence, chunk.HeadTokenDocIndex);
        if (numTok is null || headTok is null || !IsKnown(knownMask, headTok.DocumentIndex))
            return;

        string numNorm = UkrainianWordNormalizer.NormalizeForLexicon(numTok.NormalizedText);
        if (!_profile.NumeralAgreements.TryGetValue(numNorm, out NumeralExpectation? exp) || !exp.RequiresStrictAgreement)
            return;

        PackedUkTag[] headTags = packedByToken[headTok.DocumentIndex];
        IReadOnlyList<MorphologicalEntry> headEntries = candidatesByToken[headTok.DocumentIndex];
        if (!IsStrictlyPos(headTags, PartOfSpeech.Noun) || HasAnyUninflectedOrAbbr(headTags) || headEntries.Count == 0)
            return;

        CaseMask expectedCases = MorphBitmaskCodec.ToCaseMask(exp.Cases);
        NumberMask expectedNumber = MorphBitmaskCodec.ToNumberMask(exp.Number);
        GenderMask allowedGenders = MorphBitmaskCodec.ToGenderMask(exp.EffectiveAllowedGenders);

        bool caseAndNumOk = false;
        for (int i = 0; i < headTags.Length; i++)
        {
            if (MorphBitmaskCodec.UnifyNumeralNoun(headTags[i], expectedCases, expectedNumber))
            {
                caseAndNumOk = true;
                break;
            }
        }

        if (!caseAndNumOk)
        {
            CaseMask repairCases = exp.IsPaucal ? CaseMask.Nominative : expectedCases;
            conflicts.Add(new AgreementConflict(
                ConflictRelationKind.NumeralNounAgreement,
                SyntacticChunkKind.NumeralPhrase,
                numTok.DocumentIndex,
                headTok.DocumentIndex,
                PartOfSpeech.Noun,
                repairCases,
                GenderMask.None,
                expectedNumber,
                AnimacyMask.None,
                PersonMask.None,
                TenseMask.None,
                RequiresInfinitive: false));
            return;
        }

        if (allowedGenders != GenderMask.None)
        {
            GenderMask headGender = ResolveEffectiveNounGender(headTags, headEntries);
            if (headGender != GenderMask.None && (headGender & allowedGenders) == GenderMask.None)
            {
                conflicts.Add(new AgreementConflict(
                    ConflictRelationKind.NumeralGenderAgreement,
                    SyntacticChunkKind.NumeralPhrase,
                    headTok.DocumentIndex,
                    numTok.DocumentIndex,
                    PartOfSpeech.Numeral,
                    CaseMask.Nominative,
                    headGender,
                    NumberMask.None,
                    AnimacyMask.None,
                    PersonMask.None,
                    TenseMask.None,
                    RequiresInfinitive: false));
            }
        }

        if (chunk.ModifierTokenDocIndices.Count > 0)
        {
            EvaluateNounPhraseConflicts(
                sentence,
                chunk,
                candidatesByToken,
                packedByToken,
                knownMask,
                CaseMask.None,
                isPaucalNumP: exp.IsPaucal,
                conflicts);
        }
    }

    private void EvaluateNounPhraseConflicts(
        Sentence sentence,
        SyntacticChunk chunk,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        CaseMask governingPrepCases,
        bool isPaucalNumP,
        List<AgreementConflict> conflicts)
    {
        Token? headTok = TryGetSentenceToken(sentence, chunk.HeadTokenDocIndex);
        if (headTok is null || !IsKnown(knownMask, headTok.DocumentIndex))
            return;

        string headNorm = UkrainianWordNormalizer.NormalizeForLexicon(headTok.NormalizedText);
        if (_profile.PronounForms.Contains(headNorm))
            return;

        PackedUkTag[] headTags = packedByToken[headTok.DocumentIndex];
        if (headTags.Length == 0 || HasAnyUninflectedOrAbbr(headTags))
            return;

        bool headIsStrictNoun = IsStrictlyPos(headTags, PartOfSpeech.Noun);
        bool headIsNounOrAdj = !headIsStrictNoun && AllAreNounOrAdjective(headTags) && HasPos(headTags, PartOfSpeech.Noun);
        if (!headIsStrictNoun && !headIsNounOrAdj)
            return;

        if (chunk.HasCoordinatedModifiers &&
            chunk.ModifierTokenDocIndices.Count >= 2 &&
            IsDistributiveSingularCoordination(chunk.ModifierTokenDocIndices, headTags, governingPrepCases, packedByToken, knownMask))
        {
            return;
        }

        bool isUnprepositionedNp = governingPrepCases == CaseMask.None && !isPaucalNumP;
        int obliqueComplementStartIdx = isUnprepositionedNp && !chunk.HasCoordinatedModifiers && chunk.ModifierTokenDocIndices.Count >= 2
            ? FindObliqueComplementTailStart(sentence, chunk.ModifierTokenDocIndices, headTags, candidatesByToken, packedByToken, knownMask)
            : -1;

        AggregatedNominal headAgg = AggregateNominal(headTags, PartOfSpeech.Noun);
        CaseMask targetCases = governingPrepCases != CaseMask.None && (headAgg.Cases & governingPrepCases) != CaseMask.None
            ? headAgg.Cases & governingPrepCases
            : headAgg.Cases;

        for (int m = 0; m < chunk.ModifierTokenDocIndices.Count; m++)
        {
            if (obliqueComplementStartIdx > 0 && m < obliqueComplementStartIdx)
                continue;

            int modIdx = chunk.ModifierTokenDocIndices[m];
            if (!IsKnown(knownMask, modIdx))
                continue;

            PackedUkTag[] modTags = packedByToken[modIdx];
            IReadOnlyList<MorphologicalEntry> modEntries = candidatesByToken[modIdx];

            if (!IsStrictlyPos(modTags, PartOfSpeech.Adjective) || HasAnyUninflectedOrAbbr(modTags) || modEntries.Count == 0)
                continue;

            if (IsRelativePronominalAdjective(modEntries))
                continue;

            if (isPaucalNumP && HasAdjectiveReading(modTags, CaseMask.Genitive, NumberMask.Plural))
                continue;

            if (isUnprepositionedNp)
            {
                Token? modTok = TryGetSentenceToken(sentence, modIdx);
                if (modTok is not null)
                {
                    if (IsCopularPredicativeBeforeObliqueNoun(sentence, modTok, modTags, headTags, candidatesByToken, packedByToken))
                        continue;

                    if (m == chunk.ModifierTokenDocIndices.Count - 1 &&
                        IsBareParticipleGoverningObliqueHead(sentence, modTok, modEntries, modTags, headTags))
                    {
                        continue;
                    }
                }
            }

            if (AnyNominalPairAgrees(modTags, headTags))
                continue;

            conflicts.Add(new AgreementConflict(
                ConflictRelationKind.AdjectiveNounAgreement,
                chunk.Kind,
                headTok.DocumentIndex,
                modIdx,
                PartOfSpeech.Adjective,
                targetCases,
                headAgg.Numbers == NumberMask.Plural ? GenderMask.None : headAgg.Genders,
                headAgg.Numbers,
                headAgg.Animacy,
                PersonMask.None,
                TenseMask.None,
                RequiresInfinitive: false));
        }
    }

    private void EvaluateModifiersAgainstExplicitTarget(
        SyntacticChunk chunk,
        Token headTok,
        CaseMask targetCases,
        GenderMask targetGenders,
        NumberMask targetNumbers,
        AnimacyMask targetAnimacy,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        List<AgreementConflict> conflicts)
    {
        for (int m = 0; m < chunk.ModifierTokenDocIndices.Count; m++)
        {
            int modIdx = chunk.ModifierTokenDocIndices[m];
            if (!IsKnown(knownMask, modIdx))
                continue;

            PackedUkTag[] modTags = packedByToken[modIdx];
            IReadOnlyList<MorphologicalEntry> modEntries = candidatesByToken[modIdx];
            if (!IsStrictlyPos(modTags, PartOfSpeech.Adjective) || HasAnyUninflectedOrAbbr(modTags) || modEntries.Count == 0)
                continue;

            if (IsRelativePronominalAdjective(modEntries))
                continue;

            bool agrees = false;
            for (int a = 0; a < modTags.Length; a++)
            {
                PackedUkTag mt = modTags[a];
                bool caseOk = targetCases == CaseMask.None || (mt.Cases & targetCases) != CaseMask.None;
                bool numOk = targetNumbers == NumberMask.None || mt.Number == NumberMask.None || (mt.Number & targetNumbers) != NumberMask.None;
                bool genOk = targetNumbers == NumberMask.Plural || targetGenders == GenderMask.None || mt.Gender == GenderMask.None || (mt.Gender & targetGenders) != GenderMask.None;

                if (caseOk && numOk && genOk)
                {
                    agrees = true;
                    break;
                }
            }

            if (!agrees)
            {
                conflicts.Add(new AgreementConflict(
                    ConflictRelationKind.AdjectiveNounAgreement,
                    chunk.Kind,
                    headTok.DocumentIndex,
                    modIdx,
                    PartOfSpeech.Adjective,
                    targetCases,
                    targetNumbers == NumberMask.Plural ? GenderMask.None : targetGenders,
                    targetNumbers,
                    targetAnimacy,
                    PersonMask.None,
                    TenseMask.None,
                    RequiresInfinitive: false));
            }
        }
    }

    private void EvaluateVerbPhraseConflicts(
        Sentence sentence,
        SyntacticChunk chunk,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        bool[] knownMask,
        List<AgreementConflict> conflicts)
    {
        Token? govTok = TryGetSentenceToken(sentence, chunk.GovernorTokenDocIndex);
        Token? verbTok = TryGetSentenceToken(sentence, chunk.HeadTokenDocIndex);
        if (govTok is null || verbTok is null || !IsKnown(knownMask, verbTok.DocumentIndex))
            return;

        string govNorm = UkrainianWordNormalizer.NormalizeForLexicon(govTok.NormalizedText);
        PackedUkTag[] verbTags = packedByToken[verbTok.DocumentIndex];
        if (!IsStrictlyPos(verbTags, PartOfSpeech.Verb))
            return;

        // 1. Relation R5: Modal/Predicative + Infinitive ("треба читаю" -> "читати")
        // Protect copular auxiliaries ("треба було перевірити", "можна буде уточнити").
        if (_profile.StrictInfinitivePredicates.Contains(govNorm))
        {
            if (HasAnyLemma(candidatesByToken[verbTok.DocumentIndex], _profile.CopularVerbLemmas))
                return;

            for (int i = 0; i < verbTags.Length; i++)
            {
                if (verbTags[i].IsInfinitive)
                    return;
            }

            conflicts.Add(new AgreementConflict(
                ConflictRelationKind.ModalInfinitiveGovernment,
                SyntacticChunkKind.VerbPhrase,
                govTok.DocumentIndex,
                verbTok.DocumentIndex,
                PartOfSpeech.Verb,
                CaseMask.None,
                GenderMask.None,
                NumberMask.None,
                AnimacyMask.None,
                PersonMask.None,
                TenseMask.None,
                RequiresInfinitive: true));
            return;
        }

        // 2. Relation R4: Subject + Finite Verb ("Студенти читає" -> "читають", "Книга лежав" -> "лежала")
        if (!_profile.RepairThresholds.EnableSubjectVerbAgreement)
            return;

        if (!AllAreFiniteVerbs(verbTags))
            return;

        if (_profile.PersonalPronouns.TryGetValue(govNorm, out PronounSubjectInfo? pronInfo))
        {
            if (chunk.PrecededByCoordinatingConjunction && HasAnyVerbNumber(verbTags, NumberMask.Plural))
                return;

            for (int v = 0; v < verbTags.Length; v++)
            {
                if (MorphBitmaskCodec.UnifySubjectVerb(default, verbTags[v], pronInfo))
                    return;
            }

            TenseMask origTense = ExtractPrimaryTense(verbTags);
            NumberMask expNum = MorphBitmaskCodec.ToNumberMask(pronInfo.Number);
            GenderMask expGen = origTense == TenseMask.Past && expNum == NumberMask.Singular
                ? MorphBitmaskCodec.ToGenderMask(pronInfo.Gender)
                : GenderMask.None;
            PersonMask expPerson = origTense != TenseMask.Past
                ? MorphBitmaskCodec.ToPersonMask(pronInfo.Person)
                : PersonMask.None;

            conflicts.Add(new AgreementConflict(
                ConflictRelationKind.SubjectVerbAgreement,
                SyntacticChunkKind.VerbPhrase,
                govTok.DocumentIndex,
                verbTok.DocumentIndex,
                PartOfSpeech.Verb,
                CaseMask.None,
                expGen,
                expNum,
                AnimacyMask.None,
                expPerson,
                origTense,
                RequiresInfinitive: false));
            return;
        }

        PackedUkTag[] subjTags = packedByToken[govTok.DocumentIndex];
        if (!IsEligibleNominativeSubjectNoun(sentence, govTok, verbTok, subjTags, verbTags, packedByToken, knownMask))
            return;

        if (chunk.PrecededByCoordinatingConjunction && HasAnyVerbNumber(verbTags, NumberMask.Plural))
            return;

        for (int s = 0; s < subjTags.Length; s++)
        {
            for (int v = 0; v < verbTags.Length; v++)
            {
                if (MorphBitmaskCodec.UnifySubjectVerb(subjTags[s], verbTags[v]))
                    return;
            }
        }

        AggregatedNominal subjAgg = AggregateNominal(subjTags, PartOfSpeech.Noun);
        TenseMask verbTense = ExtractPrimaryTense(verbTags);
        GenderMask targetGen = verbTense == TenseMask.Past && subjAgg.Numbers == NumberMask.Singular
            ? subjAgg.Genders
            : GenderMask.None;
        PersonMask targetPerson = verbTense != TenseMask.Past ? PersonMask.Third : PersonMask.None;

        conflicts.Add(new AgreementConflict(
            ConflictRelationKind.SubjectVerbAgreement,
            SyntacticChunkKind.VerbPhrase,
            govTok.DocumentIndex,
            verbTok.DocumentIndex,
            PartOfSpeech.Verb,
            CaseMask.None,
            targetGen,
            subjAgg.Numbers,
            AnimacyMask.None,
            targetPerson,
            verbTense,
            RequiresInfinitive: false));
    }

    private GenderMask ResolveEffectiveNounGender(
        PackedUkTag[] headTags,
        IReadOnlyList<MorphologicalEntry> headEntries)
    {
        GenderMask direct = GenderMask.None;
        for (int i = 0; i < headTags.Length; i++)
        {
            if (headTags[i].Pos == PartOfSpeech.Noun && headTags[i].Gender != GenderMask.None)
                direct |= headTags[i].Gender;
        }

        if (direct != GenderMask.None)
            return direct;

        GenderMask lemmaGender = GenderMask.None;
        for (int i = 0; i < headEntries.Count; i++)
        {
            if (headEntries[i].Tag is not UkMorphologyTag { PartOfSpeech: PartOfSpeech.Noun })
                continue;

            IReadOnlyList<MorphologicalEntry> lemmaAnalyses = _lexicon.Analyze(headEntries[i].Lemma);
            for (int l = 0; l < lemmaAnalyses.Count; l++)
            {
                if (lemmaAnalyses[l].Tag is UkMorphologyTag { PartOfSpeech: PartOfSpeech.Noun } lt &&
                    lt.Gender != GrammarGender.None)
                {
                    lemmaGender |= MorphBitmaskCodec.ToGenderMask(lt.Gender);
                }
            }
        }

        return lemmaGender;
    }

    private bool IsRelativePronominalAdjective(IReadOnlyList<MorphologicalEntry> modEntries)
    {
        for (int i = 0; i < modEntries.Count; i++)
        {
            if (_profile.RelativePronominalAdjLemmas.Contains(modEntries[i].Lemma))
                return true;
        }

        return false;
    }

    private static bool IsDistributiveSingularCoordination(
        IReadOnlyList<int> modifierDocIndices,
        PackedUkTag[] headTags,
        CaseMask governingPrepCases,
        PackedUkTag[][] packedByToken,
        bool[] knownMask)
    {
        CaseMask headPluralCases = CaseMask.None;
        for (int n = 0; n < headTags.Length; n++)
        {
            PackedUkTag h = headTags[n];
            if (h.Pos is PartOfSpeech.Noun or PartOfSpeech.Pronoun &&
                !h.IsUninflected &&
                (h.Number & NumberMask.Plural) != NumberMask.None)
            {
                headPluralCases |= h.Cases;
            }
        }

        if (governingPrepCases != CaseMask.None)
            headPluralCases &= governingPrepCases;

        if (headPluralCases == CaseMask.None)
            return false;

        for (int m = 0; m < modifierDocIndices.Count; m++)
        {
            int modIdx = modifierDocIndices[m];
            if (!IsKnown(knownMask, modIdx) || !IsStrictlyPos(packedByToken[modIdx], PartOfSpeech.Adjective))
                return false;
        }

        PackedUkTag[] firstTags = packedByToken[modifierDocIndices[0]];
        for (int a = 0; a < firstTags.Length; a++)
        {
            PackedUkTag t0 = firstTags[a];
            if ((t0.Number & NumberMask.Singular) == NumberMask.None)
                continue;

            CaseMask commonCases = t0.Cases & headPluralCases;
            if (commonCases == CaseMask.None)
                continue;

            GenderMask commonGender = t0.Gender == GenderMask.None ? GenderMask.All : t0.Gender;
            bool allMatch = true;

            for (int m = 1; m < modifierDocIndices.Count; m++)
            {
                PackedUkTag[] peerTags = packedByToken[modifierDocIndices[m]];
                CaseMask nextCases = CaseMask.None;
                GenderMask nextGender = GenderMask.None;

                for (int p = 0; p < peerTags.Length; p++)
                {
                    PackedUkTag tm = peerTags[p];
                    if ((tm.Number & NumberMask.Singular) == NumberMask.None)
                        continue;

                    CaseMask sharedC = tm.Cases & commonCases;
                    if (sharedC == CaseMask.None)
                        continue;

                    GenderMask sharedG = tm.Gender == GenderMask.None ? commonGender : (tm.Gender & commonGender);
                    if (sharedG == GenderMask.None)
                        continue;

                    nextCases |= sharedC;
                    nextGender |= sharedG;
                }

                if (nextCases == CaseMask.None || nextGender == GenderMask.None)
                {
                    allMatch = false;
                    break;
                }

                commonCases = nextCases;
                commonGender = nextGender;
            }

            if (allMatch)
                return true;
        }

        return false;
    }

    private static int FindObliqueComplementTailStart(
        Sentence sentence,
        IReadOnlyList<int> modifierDocIndices,
        PackedUkTag[] headTags,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        bool[] knownMask)
    {
        const CaseMask complementCases = CaseMask.Genitive | CaseMask.Dative | CaseMask.Instrumental;

        for (int k = 1; k < modifierDocIndices.Count; k++)
        {
            bool hasEarlierParticipleOrNegated = false;
            for (int p = 0; p < k; p++)
            {
                int pIdx = modifierDocIndices[p];
                if (!IsKnown(knownMask, pIdx))
                    continue;

                Token? pTok = TryGetSentenceToken(sentence, pIdx);
                if (pTok is not null && IsParticipleOrNegatedModifier(sentence, pTok, candidatesByToken[pIdx]))
                {
                    hasEarlierParticipleOrNegated = true;
                    break;
                }
            }

            if (!hasEarlierParticipleOrNegated)
                continue;

            if (TailAgreesInObliqueCase(modifierDocIndices, k, headTags, complementCases, packedByToken, knownMask))
                return k;
        }

        return -1;
    }

    private static bool TailAgreesInObliqueCase(
        IReadOnlyList<int> modifierDocIndices,
        int startModIdx,
        PackedUkTag[] headTags,
        CaseMask allowedObliqueCases,
        PackedUkTag[][] packedByToken,
        bool[] knownMask)
    {
        CaseMask sharedCases = AggregateNominal(headTags, PartOfSpeech.Noun).Cases & allowedObliqueCases;
        if (sharedCases == CaseMask.None)
            return false;

        for (int m = startModIdx; m < modifierDocIndices.Count; m++)
        {
            int modIdx = modifierDocIndices[m];
            if (!IsKnown(knownMask, modIdx))
                return false;

            PackedUkTag[] modTags = packedByToken[modIdx];
            if (!IsStrictlyPos(modTags, PartOfSpeech.Adjective))
                return false;

            if (!AnyNominalPairAgreesInCases(modTags, headTags, sharedCases, out CaseMask pairCases))
                return false;

            sharedCases &= pairCases;
            if (sharedCases == CaseMask.None)
                return false;
        }

        return true;
    }

    private static bool AnyNominalPairAgreesInCases(
        PackedUkTag[] modTags,
        PackedUkTag[] headTags,
        CaseMask allowedCases,
        out CaseMask matchedCases)
    {
        matchedCases = CaseMask.None;

        for (int a = 0; a < modTags.Length; a++)
        {
            for (int n = 0; n < headTags.Length; n++)
            {
                if (!MorphBitmaskCodec.UnifyAdjectiveNoun(modTags[a], headTags[n]))
                    continue;

                CaseMask overlap = modTags[a].Cases & headTags[n].Cases & allowedCases;
                if (overlap != CaseMask.None)
                    matchedCases |= overlap;
            }
        }

        return matchedCases != CaseMask.None;
    }

    private bool IsCopularPredicativeBeforeObliqueNoun(
        Sentence sentence,
        Token modTok,
        PackedUkTag[] modTags,
        PackedUkTag[] headTags,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken)
    {
        if (HasAnyCase(headTags, CaseMask.Nominative | CaseMask.Accusative) ||
            !HasAnyCase(headTags, CaseMask.Genitive | CaseMask.Dative | CaseMask.Instrumental) ||
            !HasAnyCase(modTags, CaseMask.Nominative | CaseMask.Instrumental))
        {
            return false;
        }

        int modLocal = modTok.DocumentIndex - sentence.TokenStartIndex;
        if (modLocal <= 0)
            return false;

        int skipped = 0;
        for (int i = modLocal - 1; i >= 0; i--)
        {
            Token tok = sentence.Tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;

            if (tok.Kind != TokenKind.Word)
                return false;

            string norm = UkrainianWordNormalizer.NormalizeForLexicon(tok.NormalizedText);
            PackedUkTag[] prevTags = (uint)tok.DocumentIndex < (uint)packedByToken.Length
                ? packedByToken[tok.DocumentIndex] ?? []
                : [];

            bool isSafeIntervener =
                string.Equals(norm, "не", StringComparison.Ordinal) ||
                _profile.DegreeAdverbs.Contains(norm) ||
                _profile.InterveningParticles.Contains(norm) ||
                IsStrictlyPos(prevTags, PartOfSpeech.Adverb);

            if (isSafeIntervener && skipped < 3)
            {
                skipped++;
                continue;
            }

            return HasPos(prevTags, PartOfSpeech.Verb) &&
                   HasAnyLemma(candidatesByToken[tok.DocumentIndex], _profile.CopularVerbLemmas);
        }

        return false;
    }

    private static bool IsBareParticipleGoverningObliqueHead(
        Sentence sentence,
        Token modTok,
        IReadOnlyList<MorphologicalEntry> modEntries,
        PackedUkTag[] modTags,
        PackedUkTag[] headTags)
    {
        if (!IsParticipleOrNegatedModifier(sentence, modTok, modEntries))
            return false;

        if (!HasAnyCase(headTags, CaseMask.Nominative | CaseMask.Accusative) &&
            HasAnyCase(headTags, CaseMask.Genitive | CaseMask.Dative | CaseMask.Instrumental))
        {
            return true;
        }

        return HasAnyCase(modTags, CaseMask.Nominative) &&
               HasAnyCase(headTags, CaseMask.Dative | CaseMask.Instrumental);
    }

    private static bool IsParticipleOrNegatedModifier(
        Sentence sentence,
        Token modTok,
        IReadOnlyList<MorphologicalEntry> modEntries)
    {
        int modLocal = modTok.DocumentIndex - sentence.TokenStartIndex;
        for (int i = modLocal - 1; i >= 0; i--)
        {
            Token prev = sentence.Tokens[i];
            if (prev.IsWhitespaceOrNewLine)
                continue;

            if (prev.Kind == TokenKind.Word &&
                string.Equals(UkrainianWordNormalizer.NormalizeForLexicon(prev.NormalizedText), "не", StringComparison.Ordinal))
            {
                return true;
            }

            break;
        }

        for (int e = 0; e < modEntries.Count; e++)
        {
            if (modEntries[e].Tag is not UkMorphologyTag { PartOfSpeech: PartOfSpeech.Adjective })
                continue;

            string lemma = modEntries[e].Lemma;
            for (int s = 0; s < _participleLemmaSuffixes.Length; s++)
            {
                if (lemma.EndsWith(_participleLemmaSuffixes[s], StringComparison.Ordinal))
                    return true;
            }
        }

        return false;
    }

    private static bool HasAnyLemma(IReadOnlyList<MorphologicalEntry>? entries, FrozenSet<string> lemmas)
    {
        if (entries is null || entries.Count == 0)
            return false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (lemmas.Contains(entries[i].Lemma))
                return true;
        }

        return false;
    }

    private static bool NarrowByCaseMask(
        int docIdx,
        CaseMask allowedCases,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken)
    {
        IReadOnlyList<MorphologicalEntry> entries = candidatesByToken[docIdx];
        PackedUkTag[] packed = packedByToken[docIdx];
        if (entries.Count <= 1 || packed.Length != entries.Count)
            return false;

        var keptEntries = new List<MorphologicalEntry>(entries.Count);
        var keptPacked = new List<PackedUkTag>(packed.Length);

        for (int i = 0; i < packed.Length; i++)
        {
            PackedUkTag tag = packed[i];
            bool caseBearing = tag.Pos is PartOfSpeech.Noun or PartOfSpeech.Adjective or PartOfSpeech.Pronoun or PartOfSpeech.Numeral;
            if (caseBearing && MorphBitmaskCodec.UnifyPrepositionCase(tag, allowedCases))
            {
                keptEntries.Add(entries[i]);
                keptPacked.Add(tag);
            }
        }

        if (keptEntries.Count == 0 || keptEntries.Count == entries.Count)
            return false;

        candidatesByToken[docIdx] = keptEntries;
        packedByToken[docIdx] = [.. keptPacked];
        return true;
    }

    private static bool NarrowByNumeral(
        int headIdx,
        CaseMask expectedCases,
        NumberMask expectedNumber,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken)
    {
        IReadOnlyList<MorphologicalEntry> entries = candidatesByToken[headIdx];
        PackedUkTag[] packed = packedByToken[headIdx];
        if (entries.Count <= 1 || packed.Length != entries.Count)
            return false;

        var keptEntries = new List<MorphologicalEntry>(entries.Count);
        var keptPacked = new List<PackedUkTag>(packed.Length);

        for (int i = 0; i < packed.Length; i++)
        {
            if (packed[i].Pos == PartOfSpeech.Noun &&
                MorphBitmaskCodec.UnifyNumeralNoun(packed[i], expectedCases, expectedNumber))
            {
                keptEntries.Add(entries[i]);
                keptPacked.Add(packed[i]);
            }
        }

        if (keptEntries.Count == 0 || keptEntries.Count == entries.Count)
            return false;

        candidatesByToken[headIdx] = keptEntries;
        packedByToken[headIdx] = [.. keptPacked];
        return true;
    }

    private static bool NarrowModifiersAgainstHead(
        int modIdx,
        int headIdx,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken)
    {
        IReadOnlyList<MorphologicalEntry> modEntries = candidatesByToken[modIdx];
        PackedUkTag[] modPacked = packedByToken[modIdx];
        PackedUkTag[] headPacked = packedByToken[headIdx];
        if (modEntries.Count <= 1 || modPacked.Length != modEntries.Count || headPacked.Length == 0)
            return false;

        var keptEntries = new List<MorphologicalEntry>(modEntries.Count);
        var keptPacked = new List<PackedUkTag>(modPacked.Length);

        for (int a = 0; a < modPacked.Length; a++)
        {
            if (modPacked[a].Pos != PartOfSpeech.Adjective)
                continue;

            for (int n = 0; n < headPacked.Length; n++)
            {
                if (headPacked[n].Pos is PartOfSpeech.Noun or PartOfSpeech.Pronoun &&
                    MorphBitmaskCodec.UnifyAdjectiveNoun(modPacked[a], headPacked[n]))
                {
                    keptEntries.Add(modEntries[a]);
                    keptPacked.Add(modPacked[a]);
                    break;
                }
            }
        }

        if (keptEntries.Count == 0 || keptEntries.Count == modEntries.Count)
            return false;

        candidatesByToken[modIdx] = keptEntries;
        packedByToken[modIdx] = [.. keptPacked];
        return true;
    }

    private static bool NarrowHeadAgainstModifier(
        int headIdx,
        int modIdx,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken)
    {
        IReadOnlyList<MorphologicalEntry> headEntries = candidatesByToken[headIdx];
        PackedUkTag[] headPacked = packedByToken[headIdx];
        PackedUkTag[] modPacked = packedByToken[modIdx];
        if (headEntries.Count <= 1 || headPacked.Length != headEntries.Count || modPacked.Length == 0)
            return false;

        var keptEntries = new List<MorphologicalEntry>(headEntries.Count);
        var keptPacked = new List<PackedUkTag>(headPacked.Length);

        for (int n = 0; n < headPacked.Length; n++)
        {
            if (headPacked[n].Pos is not (PartOfSpeech.Noun or PartOfSpeech.Pronoun))
                continue;

            for (int a = 0; a < modPacked.Length; a++)
            {
                if (modPacked[a].Pos == PartOfSpeech.Adjective &&
                    MorphBitmaskCodec.UnifyAdjectiveNoun(modPacked[a], headPacked[n]))
                {
                    keptEntries.Add(headEntries[n]);
                    keptPacked.Add(headPacked[n]);
                    break;
                }
            }
        }

        if (keptEntries.Count == 0 || keptEntries.Count == headEntries.Count)
            return false;

        candidatesByToken[headIdx] = keptEntries;
        packedByToken[headIdx] = [.. keptPacked];
        return true;
    }

    private static bool NarrowAdjectiveAgainstAdjective(
        int targetIdx,
        int peerIdx,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken)
    {
        IReadOnlyList<MorphologicalEntry> targetEntries = candidatesByToken[targetIdx];
        PackedUkTag[] targetPacked = packedByToken[targetIdx];
        PackedUkTag[] peerPacked = packedByToken[peerIdx];
        if (targetEntries.Count <= 1 || targetPacked.Length != targetEntries.Count || peerPacked.Length == 0)
            return false;

        var keptEntries = new List<MorphologicalEntry>(targetEntries.Count);
        var keptPacked = new List<PackedUkTag>(targetPacked.Length);

        for (int t = 0; t < targetPacked.Length; t++)
        {
            if (targetPacked[t].Pos != PartOfSpeech.Adjective)
                continue;

            for (int p = 0; p < peerPacked.Length; p++)
            {
                if (peerPacked[p].Pos == PartOfSpeech.Adjective &&
                    MorphBitmaskCodec.UnifyAdjectiveNoun(targetPacked[t], peerPacked[p]))
                {
                    keptEntries.Add(targetEntries[t]);
                    keptPacked.Add(targetPacked[t]);
                    break;
                }
            }
        }

        if (keptEntries.Count == 0 || keptEntries.Count == targetEntries.Count)
            return false;

        candidatesByToken[targetIdx] = keptEntries;
        packedByToken[targetIdx] = [.. keptPacked];
        return true;
    }

    private static MorphologicalEntry SelectBestResolvedEntry(
        IReadOnlyList<MorphologicalEntry> entries,
        PackedUkTag[]? packed)
    {
        if (entries.Count == 1 || packed is null || packed.Length != entries.Count)
            return entries[0];

        int bestIdx = 0;
        byte bestTier = MorphBitmaskCodec.ComputeQualityTier(packed[0]);

        for (int i = 1; i < packed.Length; i++)
        {
            byte tier = MorphBitmaskCodec.ComputeQualityTier(packed[i]);
            if (tier < bestTier)
            {
                bestTier = tier;
                bestIdx = i;
            }
        }

        return entries[bestIdx];
    }

    private static CaseMask ResolvePreferredPrepositionCase(
        CaseMask prepCases,
        IReadOnlyList<int> modifierDocIndices,
        PackedUkTag[][] packedByToken,
        bool[] knownMask)
    {
        for (int m = 0; m < modifierDocIndices.Count; m++)
        {
            int modIdx = modifierDocIndices[m];
            if (!IsKnown(knownMask, modIdx))
                continue;

            CaseMask modCases = AggregateNominal(packedByToken[modIdx], PartOfSpeech.Adjective).Cases;
            CaseMask intersection = prepCases & modCases;
            if (intersection != CaseMask.None)
                return intersection;
        }

        return prepCases;
    }

    private static CaseMask ExtractMatchingObliqueCases(PackedUkTag[] modTags, CaseMask prepCases)
    {
        CaseMask obliqueAllowed = prepCases & CaseMask.Oblique;
        if (obliqueAllowed == CaseMask.None)
            return CaseMask.None;

        CaseMask matched = CaseMask.None;
        for (int i = 0; i < modTags.Length; i++)
        {
            if (modTags[i].Pos == PartOfSpeech.Adjective)
                matched |= modTags[i].Cases & obliqueAllowed;
        }

        return matched;
    }

    private static bool GenderAndNumberAgree(PackedUkTag[] modTags, PackedUkTag[] headTags)
    {
        for (int a = 0; a < modTags.Length; a++)
        {
            PackedUkTag m = modTags[a];
            if (m.Pos != PartOfSpeech.Adjective)
                continue;

            for (int n = 0; n < headTags.Length; n++)
            {
                PackedUkTag h = headTags[n];
                if (h.Pos != PartOfSpeech.Noun)
                    continue;

                bool numOk = m.Number == NumberMask.None || h.Number == NumberMask.None || (m.Number & h.Number) != NumberMask.None;
                bool isPlural = h.Number == NumberMask.Plural || m.Number == NumberMask.Plural;
                bool genOk = isPlural || m.Gender == GenderMask.None || h.Gender == GenderMask.None || (m.Gender & h.Gender) != GenderMask.None;

                if (numOk && genOk)
                    return true;
            }
        }

        return false;
    }

    private static bool AnyNominalPairAgrees(PackedUkTag[] modTags, PackedUkTag[] headTags)
    {
        for (int a = 0; a < modTags.Length; a++)
        {
            for (int n = 0; n < headTags.Length; n++)
            {
                if (MorphBitmaskCodec.UnifyAdjectiveNoun(modTags[a], headTags[n]))
                    return true;
            }
        }

        return false;
    }

    private static bool AnySatisfiesPrepositionCase(PackedUkTag[] tags, CaseMask allowedCases)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if (MorphBitmaskCodec.UnifyPrepositionCase(tags[i], allowedCases))
                return true;
        }

        return false;
    }

    private static bool HasAdjectiveReading(PackedUkTag[] tags, CaseMask requiredCase, NumberMask requiredNumber)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].Pos == PartOfSpeech.Adjective &&
                (tags[i].Cases & requiredCase) != CaseMask.None &&
                (tags[i].Number & requiredNumber) != NumberMask.None)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a pre-verbal noun is an eligible Nominative subject candidate.
    /// Accepts pure Nominative/Vocative nouns as well as Animate plural nouns carrying secondary
    /// VESUM Accusative forms (e.g., "студенти" for "піти в студенти"), while rejecting Inanimate
    /// {Nom, Acc} fronted objects/temporal adjuncts and OVS clauses with an agreeing post-verbal subject.
    /// </summary>
    private static bool IsEligibleNominativeSubjectNoun(
        Sentence sentence,
        Token govTok,
        Token verbTok,
        PackedUkTag[] subjTags,
        PackedUkTag[] verbTags,
        PackedUkTag[][] packedByToken,
        bool[] knownMask)
    {
        if (subjTags.Length == 0 || HasAnyUninflectedOrAbbr(subjTags))
            return false;

        bool hasAnyNom = false;
        bool hasTierZeroNom = false;
        bool hasAnyAcc = false;
        bool hasAnimateNom = false;
        bool hasNonRareTierAcc = false;

        const CaseMask hardObliqueCases =
            CaseMask.Genitive | CaseMask.Dative | CaseMask.Instrumental | CaseMask.Locative;

        for (int i = 0; i < subjTags.Length; i++)
        {
            PackedUkTag t = subjTags[i];
            if (t.Pos != PartOfSpeech.Noun)
                return false;

            if ((t.Cases & hardObliqueCases) != CaseMask.None)
                return false;

            if ((t.Cases & CaseMask.Nominative) != CaseMask.None)
            {
                hasAnyNom = true;
                if (MorphBitmaskCodec.ComputeQualityTier(t) == 0)
                    hasTierZeroNom = true;
                if (t.Animacy == AnimacyMask.Animate)
                    hasAnimateNom = true;
            }

            if ((t.Cases & CaseMask.Accusative) != CaseMask.None)
            {
                hasAnyAcc = true;
                if (!t.IsRareOrAlt && !t.IsNonStandard)
                    hasNonRareTierAcc = true;
            }
        }

        if (!hasAnyNom)
            return false;

        if (!hasAnyAcc)
            return true;

        if (!hasTierZeroNom)
            return false;

        if (!hasAnimateNom && hasNonRareTierAcc)
            return false;

        return !HasPostVerbalAgreeingNominativeSubject(sentence, govTok, verbTok, verbTags, packedByToken, knownMask);
    }

    private static bool HasPostVerbalAgreeingNominativeSubject(
        Sentence sentence,
        Token subjTok,
        Token verbTok,
        PackedUkTag[] verbTags,
        PackedUkTag[][] packedByToken,
        bool[] knownMask)
    {
        int verbLocalIdx = verbTok.DocumentIndex - sentence.TokenStartIndex;
        if (verbLocalIdx < 0)
            return false;

        IReadOnlyList<Token> tokens = sentence.Tokens;
        for (int i = verbLocalIdx + 1; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;

            if (tok.Kind == TokenKind.Punctuation)
            {
                if (tok.Text != ",")
                    break;

                continue;
            }

            if (tok.Kind != TokenKind.Word || tok.DocumentIndex == subjTok.DocumentIndex || !IsKnown(knownMask, tok.DocumentIndex))
                continue;

            PackedUkTag[] candTags = packedByToken[tok.DocumentIndex];
            for (int c = 0; c < candTags.Length; c++)
            {
                PackedUkTag ct = candTags[c];
                bool isPostVerbalNom = ct.Pos is PartOfSpeech.Noun or PartOfSpeech.Pronoun &&
                                       (ct.Cases & CaseMask.Nominative) != CaseMask.None &&
                                       ct.Cases != CaseMask.AllInflected &&
                                       ((ct.Cases & CaseMask.Accusative) == CaseMask.None || ct.Animacy == AnimacyMask.Animate);

                if (!isPostVerbalNom)
                    continue;

                for (int v = 0; v < verbTags.Length; v++)
                {
                    if (MorphBitmaskCodec.UnifySubjectVerb(ct, verbTags[v]))
                        return true;
                }
            }
        }

        return false;
    }

    private static bool AllAreFiniteVerbs(PackedUkTag[] tags)
    {
        if (tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if (!tags[i].IsFiniteVerb)
                return false;
        }

        return true;
    }

    private static bool HasAnyVerbNumber(PackedUkTag[] tags, NumberMask number)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].IsFiniteVerb && (tags[i].Number & number) != NumberMask.None)
                return true;
        }

        return false;
    }

    private static TenseMask ExtractPrimaryTense(PackedUkTag[] tags)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].IsFiniteVerb && tags[i].Tense != TenseMask.None)
                return tags[i].Tense;
        }

        return TenseMask.None;
    }

    private static bool HasAnyCase(PackedUkTag[] tags, CaseMask caseMask)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if ((tags[i].Cases & caseMask) != CaseMask.None)
                return true;
        }

        return false;
    }

    private static bool HasAnyUninflectedOrAbbr(PackedUkTag[] tags)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].IsUninflected || tags[i].IsAbbreviation)
                return true;
        }

        return false;
    }

    private static bool IsStrictlyPos(PackedUkTag[] tags, PartOfSpeech expected)
    {
        if (tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].Pos != expected)
                return false;
        }

        return true;
    }

    private static bool AllAreNounOrAdjective(PackedUkTag[] tags)
    {
        if (tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].Pos is not (PartOfSpeech.Noun or PartOfSpeech.Adjective))
                return false;
        }

        return true;
    }

    private static bool HasPos(PackedUkTag[] tags, PartOfSpeech expected)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].Pos == expected)
                return true;
        }

        return false;
    }

    private static bool IsKnown(bool[] knownMask, int docIdx) =>
        (uint)docIdx < (uint)knownMask.Length && knownMask[docIdx];

    private static Token? TryGetSentenceToken(Sentence sentence, int tokenDocIndex)
    {
        int localIdx = tokenDocIndex - sentence.TokenStartIndex;
        return (uint)localIdx < (uint)sentence.Tokens.Count ? sentence.Tokens[localIdx] : null;
    }

    private static AggregatedNominal AggregateNominal(PackedUkTag[] tags, PartOfSpeech filterPos)
    {
        CaseMask cases = CaseMask.None;
        GenderMask genders = GenderMask.None;
        NumberMask numbers = NumberMask.None;
        AnimacyMask animacy = AnimacyMask.None;

        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].Pos != filterPos)
                continue;

            cases |= tags[i].Cases;
            genders |= tags[i].Gender;
            numbers |= tags[i].Number;
            animacy |= tags[i].Animacy;
        }

        return new AggregatedNominal(cases, genders, numbers, animacy);
    }

    private static NumberMask IntersectOrKeep(NumberMask current, NumberMask incoming)
    {
        NumberMask inter = current & incoming;
        return inter != NumberMask.None ? inter : current;
    }

    private static GenderMask IntersectOrKeep(GenderMask current, GenderMask incoming)
    {
        GenderMask inter = current & incoming;
        return inter != GenderMask.None ? inter : current;
    }

    private static AnimacyMask IntersectOrKeep(AnimacyMask current, AnimacyMask incoming)
    {
        AnimacyMask inter = current & incoming;
        return inter != AnimacyMask.None ? inter : current;
    }

    private static CaseMask IntersectOrKeep(CaseMask current, CaseMask incoming)
    {
        CaseMask inter = current & incoming;
        return inter != CaseMask.None ? inter : current;
    }

    private readonly record struct AggregatedNominal(
        CaseMask Cases,
        GenderMask Genders,
        NumberMask Numbers,
        AnimacyMask Animacy);
}
