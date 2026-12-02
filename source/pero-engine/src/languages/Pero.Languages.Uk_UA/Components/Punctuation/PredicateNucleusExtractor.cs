using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Punctuation;

/// <summary>
/// Pass 2: Linear-time O(N) Predicate Nucleus Identifier covering FiniteVerb, ImperativeVerb,
/// PredicativeAdverb, ZeroCopulaNominal, and ZeroCopulaInfinitive with shared-subject linking.
/// </summary>
internal sealed class PredicateNucleusExtractor(
    PunctuationProfile profile,
    MorphologyAgreementProfile? agreementProfile = null)
{
    private readonly PunctuationProfile _profile = profile;
    private readonly MorphologyAgreementProfile? _agreementProfile = agreementProfile;

    public List<PredicateNucleus> IdentifyPredicateNuclei(
        Sentence sentence,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MweMatch> mweMatches,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        IReadOnlyList<SyntacticChunk> chunks)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count == 0)
            return [];

        HashSet<int> suppressedIdiomTokens = BuildSuppressedIdiomTokenSet(mweMatches);
        HashSet<int> ppOrNumTokens = BuildPrepositionalAndNumeralTokenSet(tokens, chunks);
        bool[] consumedInPredicate = new bool[tokens.Count];

        var nuclei = new List<PredicateNucleus>(4);

        // Sub-Phase 2A: Finite Verb, Imperative Verb, & Predicative Adverb Nuclei
        for (int i = 0; i < tokens.Count; i++)
        {
            if (consumedInPredicate[i])
                continue;

            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            int docIdx = tok.DocumentIndex;
            TokenDelimiterContext delimCtx = GetDelimiterContext(delimiterContextsByToken, docIdx);
            if (delimCtx.IsProtectedAtom)
                continue;

            PunctuationTokenFlags flags = GetFlags(flagsByToken, docIdx);
            if ((flags & PunctuationTokenFlags.IsOovToken) != 0)
                continue;

            if (IsSuppressedByNonCommaIdiom(docIdx, flags, suppressedIdiomTokens))
                continue;

            if (IsCommaIsolatedAmbiguousParenthetical(tokens, i, flags, delimCtx.NestingDepth, delimiterContextsByToken))
                continue;

            if (IsVerbNucleusCandidate(tokens, i, docIdx, flags, candidatesByToken, packedByToken, ppOrNumTokens))
            {
                if (IsCopularZeroEquationCue(tokens, i, flags, flagsByToken, delimiterContextsByToken))
                    continue;

                PredicateNucleus? absorbed = TryBuildCopularOrFutureNucleus(
                    sentence,
                    tokens,
                    i,
                    flags,
                    delimCtx.NestingDepth,
                    flagsByToken,
                    delimiterContextsByToken,
                    candidatesByToken,
                    consumedInPredicate);

                if (absorbed.HasValue)
                {
                    nuclei.Add(absorbed.Value);
                    continue;
                }

                bool isStrictFinite = IsFiniteAfterDisambiguation(docIdx, flags, candidatesByToken, packedByToken);
                PredicateNucleusKind verbKind = isStrictFinite
                    ? PredicateNucleusKind.FiniteVerb
                    : PredicateNucleusKind.ImperativeVerb;

                int endLocal = TryAbsorbGoalMotionPair(
                    tokens,
                    i,
                    delimCtx.NestingDepth,
                    flagsByToken,
                    delimiterContextsByToken,
                    candidatesByToken,
                    packedByToken,
                    consumedInPredicate);

                consumedInPredicate[i] = true;
                nuclei.Add(new PredicateNucleus(
                    nuclei.Count,
                    sentence.SentenceIndex,
                    verbKind,
                    HeadTokenDocIndex: docIdx,
                    AuxiliaryTokenDocIndex: -1,
                    SubjectTokenDocIndex: -1,
                    SpanStartTokenDocIndex: docIdx,
                    SpanEndTokenDocIndex: tokens[endLocal].DocumentIndex,
                    CoordinatedWithNucleusIndex: -1,
                    SharesSubjectWithPrevious: false));
                continue;
            }

            if ((flags & PunctuationTokenFlags.IsStrictModalPredicative) != 0 && (flags & (PunctuationTokenFlags.InsideMultiWordParenthetical | PunctuationTokenFlags.IsParentheticalStrict)) == 0)
            {
                PredicateNucleus modalNucleus = BuildModalPredicativeNucleus(
                    sentence,
                    tokens,
                    i,
                    delimCtx.NestingDepth,
                    flagsByToken,
                    delimiterContextsByToken,
                    candidatesByToken,
                    consumedInPredicate);

                nuclei.Add(modalNucleus);
            }
        }

        // Sub-Phase 2A (State Predicatives): "Надворі холодно", "Порожньо і сумно", "Мені тихо"
        for (int i = 0; i < tokens.Count; i++)
        {
            if (consumedInPredicate[i])
                continue;

            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            int docIdx = tok.DocumentIndex;
            TokenDelimiterContext delimCtx = GetDelimiterContext(delimiterContextsByToken, docIdx);
            if (delimCtx.IsProtectedAtom)
                continue;

            PunctuationTokenFlags flags = GetFlags(flagsByToken, docIdx);
            if ((flags & PunctuationTokenFlags.IsPredicativeAdverb) == 0 ||
                (flags & PunctuationTokenFlags.IsStrictModalPredicative) != 0 ||
                (flags & PunctuationTokenFlags.IsOovToken) != 0)
            {
                continue;
            }

            if (IsCommaIsolatedAmbiguousParenthetical(tokens, i, flags, delimCtx.NestingDepth, delimiterContextsByToken))
                continue;

            if (SegmentContainsFiniteNucleus(tokens, i, delimCtx.NestingDepth, nuclei, flagsByToken, delimiterContextsByToken))
                continue;

            int spanEndDoc = docIdx;
            int nextWordLocal = FindNextSignificantLocalAtSameDepth(tokens, i + 1, delimCtx.NestingDepth, delimiterContextsByToken);
            if (nextWordLocal > i &&
                (GetFlags(flagsByToken, tokens[nextWordLocal].DocumentIndex) & PunctuationTokenFlags.IsInfinitive) != 0)
            {
                consumedInPredicate[nextWordLocal] = true;
                spanEndDoc = tokens[nextWordLocal].DocumentIndex;
            }

            consumedInPredicate[i] = true;
            nuclei.Add(new PredicateNucleus(
                nuclei.Count,
                sentence.SentenceIndex,
                PredicateNucleusKind.PredicativeAdverb,
                HeadTokenDocIndex: docIdx,
                AuxiliaryTokenDocIndex: -1,
                SubjectTokenDocIndex: -1,
                SpanStartTokenDocIndex: docIdx,
                SpanEndTokenDocIndex: spanEndDoc,
                CoordinatedWithNucleusIndex: -1,
                SharesSubjectWithPrevious: false));
        }

        // Sub-Phase 2C: Zero-Copula Nominal / Infinitive Equation Nuclei (where no finite/predicative exists)
        DetectZeroCopulaNuclei(
            sentence,
            tokens,
            flagsByToken,
            delimiterContextsByToken,
            candidatesByToken,
            packedByToken,
            ppOrNumTokens,
            nuclei);

        if (nuclei.Count == 0)
            return nuclei;

        nuclei.Sort(static (a, b) => a.HeadTokenDocIndex.CompareTo(b.HeadTokenDocIndex));

        // Sub-Phase 2B: Subject Binding & Compound Predicate Linking
        ResolveSubjectsAndCompoundCoordination(
            sentence,
            nuclei,
            flagsByToken,
            delimiterContextsByToken,
            candidatesByToken,
            packedByToken,
            ppOrNumTokens,
            chunks);

        return nuclei;
    }

    private PredicateNucleus? TryBuildCopularOrFutureNucleus(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int copulaLocalIdx,
        PunctuationTokenFlags copulaFlags,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        bool[] consumedInPredicate)
    {
        if ((copulaFlags & PunctuationTokenFlags.IsCopula) == 0)
            return null;

        Token copulaTok = tokens[copulaLocalIdx];
        int copulaDoc = copulaTok.DocumentIndex;
        bool isFutureButy = IsFutureTenseCopula(candidatesByToken[copulaDoc]);

        int skipped = 0;
        for (int j = copulaLocalIdx + 1; j < tokens.Count && skipped <= 3; j++)
        {
            Token t = tokens[j];
            if (t.IsWhitespaceOrNewLine)
                continue;

            TokenDelimiterContext ctx = GetDelimiterContext(delimiterContextsByToken, t.DocumentIndex);
            if (ctx.NestingDepth > baseDepth)
                continue;
            if (ctx.NestingDepth < baseDepth || t.Kind != TokenKind.Word)
                break;

            PunctuationTokenFlags tf = GetFlags(flagsByToken, t.DocumentIndex);
            if ((tf & PunctuationTokenFlags.IsPredicativeAdverb) != 0)
            {
                consumedInPredicate[copulaLocalIdx] = true;
                consumedInPredicate[j] = true;
                int spanEndDoc = t.DocumentIndex;

                int afterPred = FindNextSignificantLocalAtSameDepth(tokens, j + 1, baseDepth, delimiterContextsByToken);
                if (afterPred > j &&
                    tokens[afterPred].Kind == TokenKind.Word &&
                    (GetFlags(flagsByToken, tokens[afterPred].DocumentIndex) & PunctuationTokenFlags.IsInfinitive) != 0)
                {
                    consumedInPredicate[afterPred] = true;
                    spanEndDoc = tokens[afterPred].DocumentIndex;
                }

                return new PredicateNucleus(
                    0,
                    sentence.SentenceIndex,
                    PredicateNucleusKind.PredicativeAdverb,
                    HeadTokenDocIndex: t.DocumentIndex,
                    AuxiliaryTokenDocIndex: copulaDoc,
                    SubjectTokenDocIndex: -1,
                    SpanStartTokenDocIndex: copulaDoc,
                    SpanEndTokenDocIndex: spanEndDoc,
                    CoordinatedWithNucleusIndex: -1,
                    SharesSubjectWithPrevious: false);
            }

            if (isFutureButy && (tf & PunctuationTokenFlags.IsInfinitive) != 0)
            {
                consumedInPredicate[copulaLocalIdx] = true;
                consumedInPredicate[j] = true;

                return new PredicateNucleus(
                    0,
                    sentence.SentenceIndex,
                    PredicateNucleusKind.FiniteVerb,
                    HeadTokenDocIndex: t.DocumentIndex,
                    AuxiliaryTokenDocIndex: copulaDoc,
                    SubjectTokenDocIndex: -1,
                    SpanStartTokenDocIndex: copulaDoc,
                    SpanEndTokenDocIndex: t.DocumentIndex,
                    CoordinatedWithNucleusIndex: -1,
                    SharesSubjectWithPrevious: false);
            }

            if ((tf & (PunctuationTokenFlags.IsDegreeOrNegationModifier | PunctuationTokenFlags.IsCopula)) != 0 ||
                IsSafeAuxiliaryParticle(t.NormalizedText))
            {
                skipped++;
                continue;
            }

            break;
        }

        return null;
    }

    private static PredicateNucleus BuildModalPredicativeNucleus(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int predLocalIdx,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        bool[] consumedInPredicate)
    {
        Token predTok = tokens[predLocalIdx];
        int predDoc = predTok.DocumentIndex;
        int auxDoc = -1;
        int spanEndDoc = predDoc;

        consumedInPredicate[predLocalIdx] = true;
        int adverbsSkipped = 0;

        for (int j = predLocalIdx + 1; j < tokens.Count && adverbsSkipped <= 3; j++)
        {
            Token t = tokens[j];
            if (t.IsWhitespaceOrNewLine)
                continue;

            TokenDelimiterContext ctx = GetDelimiterContext(delimiterContextsByToken, t.DocumentIndex);
            if (ctx.NestingDepth > baseDepth)
                continue;
            if (ctx.NestingDepth < baseDepth || t.Kind != TokenKind.Word)
                break;

            PunctuationTokenFlags tf = GetFlags(flagsByToken, t.DocumentIndex);
            if ((tf & PunctuationTokenFlags.IsCopula) != 0 && auxDoc < 0)
            {
                auxDoc = t.DocumentIndex;
                consumedInPredicate[j] = true;
                spanEndDoc = t.DocumentIndex;
                continue;
            }

            if ((tf & PunctuationTokenFlags.IsInfinitive) != 0)
            {
                consumedInPredicate[j] = true;
                spanEndDoc = t.DocumentIndex;
                break;
            }

            bool isAdverbCandidate = (uint)t.DocumentIndex < (uint)candidatesByToken.Length && candidatesByToken[t.DocumentIndex].Any(static c => c.Tag is UkMorphologyTag uk && uk.PartOfSpeech == PartOfSpeech.Adverb);
            if ((tf & (PunctuationTokenFlags.IsDegreeOrNegationModifier | PunctuationTokenFlags.IsPredicativeAdverb)) != 0 ||
                isAdverbCandidate ||
                IsSafeAuxiliaryParticle(t.NormalizedText))
            {
                adverbsSkipped++;
                continue;
            }

            break;
        }

        return new PredicateNucleus(
            0,
            sentence.SentenceIndex,
            PredicateNucleusKind.PredicativeAdverb,
            HeadTokenDocIndex: predDoc,
            AuxiliaryTokenDocIndex: auxDoc,
            SubjectTokenDocIndex: -1,
            SpanStartTokenDocIndex: predDoc,
            SpanEndTokenDocIndex: spanEndDoc,
            CoordinatedWithNucleusIndex: -1,
            SharesSubjectWithPrevious: false);
    }

    private int TryAbsorbGoalMotionPair(
        IReadOnlyList<Token> tokens,
        int firstVerbLocalIdx,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        bool[] consumedInPredicate)
    {
        int firstDoc = tokens[firstVerbLocalIdx].DocumentIndex;
        if (!HasGoalMotionLemma(candidatesByToken[firstDoc]))
            return firstVerbLocalIdx;

        int nextLocal = FindNextSignificantLocalAtSameDepth(tokens, firstVerbLocalIdx + 1, baseDepth, delimiterContextsByToken);
        if (nextLocal <= firstVerbLocalIdx || tokens[nextLocal].Kind != TokenKind.Word)
            return firstVerbLocalIdx;

        int secondDoc = tokens[nextLocal].DocumentIndex;
        PunctuationTokenFlags secondFlags = GetFlags(flagsByToken, secondDoc);
        if ((secondFlags & (PunctuationTokenFlags.IsFiniteVerb | PunctuationTokenFlags.IsImperativeCandidate)) == 0)
            return firstVerbLocalIdx;

        if (VerbGrammarTraitsMatch(packedByToken[firstDoc], packedByToken[secondDoc]))
        {
            consumedInPredicate[nextLocal] = true;
            return nextLocal;
        }

        return firstVerbLocalIdx;
    }

    private void DetectZeroCopulaNuclei(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        HashSet<int> ppOrNumTokens,
        List<PredicateNucleus> nuclei)
    {
        // Collect distinct nesting depths present in this sentence
        byte maxDepth = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            byte d = GetDelimiterContext(delimiterContextsByToken, tokens[i].DocumentIndex).NestingDepth;
            if (d > maxDepth)
                maxDepth = d;
        }

        for (byte depth = 0; depth <= maxDepth; depth++)
        {
            List<(int StartLocal, int EndLocal)> segments = SplitCandidateZeroCopulaSegments(
                tokens,
                depth,
                flagsByToken,
                delimiterContextsByToken);

            for (int s = 0; s < segments.Count; s++)
            {
                (int segStart, int segEnd) = segments[s];
                if (segEnd <= segStart)
                    continue;

                if (RangeContainsAnyNucleus(tokens, segStart, segEnd, depth, delimiterContextsByToken, nuclei))
                    continue;

                PredicateNucleus? eq = TryMatchZeroCopulaInSegment(
                    sentence,
                    tokens,
                    segStart,
                    segEnd,
                    depth,
                    flagsByToken,
                    delimiterContextsByToken,
                    candidatesByToken,
                    packedByToken,
                    ppOrNumTokens);

                if (eq.HasValue)
                    nuclei.Add(eq.Value);
            }
        }
    }

    private static List<(int StartLocal, int EndLocal)> SplitCandidateZeroCopulaSegments(
        IReadOnlyList<Token> tokens,
        byte targetDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        var segments = new List<(int, int)>(2);
        int segStart = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            TokenDelimiterContext ctx = GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex);
            if (ctx.NestingDepth != targetDepth)
            {
                if (ctx.NestingDepth < targetDepth && segStart >= 0)
                {
                    segments.Add((segStart, i - 1));
                    segStart = -1;
                }

                continue;
            }

            if (segStart < 0)
                segStart = i;

            if (tok.IsWhitespaceOrNewLine)
                continue;

            bool isHardSplit = tok.Kind == TokenKind.Punctuation && tok.Text is "," or ";" or ":";
            PunctuationTokenFlags f = GetFlags(flagsByToken, tok.DocumentIndex);

            bool isClauseConjunctionSplit =
                tok.Kind == TokenKind.Word &&
                (f & (PunctuationTokenFlags.IsSubordinatingConjunction | PunctuationTokenFlags.IsCoordinatingAdversative)) != 0;

            bool isBalancedCoordSplit =
                tok.Kind == TokenKind.Word &&
                (f & (PunctuationTokenFlags.IsCoordinatingCopulative | PunctuationTokenFlags.IsCoordinatingDisjunctive)) != 0 &&
                BothSidesHaveDashOrCue(tokens, segStart, i, targetDepth, flagsByToken, delimiterContextsByToken);

            if (isHardSplit || isClauseConjunctionSplit || isBalancedCoordSplit)
            {
                int segEnd = i - 1;
                if (segEnd >= segStart)
                    segments.Add((segStart, segEnd));

                segStart = isHardSplit ? i + 1 : i;
            }
        }

        if (segStart >= 0 && segStart < tokens.Count)
            segments.Add((segStart, tokens.Count - 1));

        return segments;
    }

    private static bool BothSidesHaveDashOrCue(
        IReadOnlyList<Token> tokens,
        int segStart,
        int conjLocalIdx,
        byte targetDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        bool leftHasDashOrCue = false;
        for (int i = segStart; i < conjLocalIdx; i++)
        {
            if (GetDelimiterContext(delimiterContextsByToken, tokens[i].DocumentIndex).NestingDepth != targetDepth)
                continue;

            if ((GetFlags(flagsByToken, tokens[i].DocumentIndex) &
                 (PunctuationTokenFlags.IsEmOrEnDash | PunctuationTokenFlags.IsPredicativeCopulaCue)) != 0)
            {
                leftHasDashOrCue = true;
                break;
            }
        }

        if (!leftHasDashOrCue)
            return false;

        for (int i = conjLocalIdx + 1; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            TokenDelimiterContext ctx = GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex);
            if (ctx.NestingDepth != targetDepth)
                continue;

            if (tok.Kind == TokenKind.Punctuation && tok.Text is "," or ";" or ":")
                break;

            if ((GetFlags(flagsByToken, tok.DocumentIndex) &
                 (PunctuationTokenFlags.IsEmOrEnDash | PunctuationTokenFlags.IsPredicativeCopulaCue)) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private static PredicateNucleus? TryMatchZeroCopulaInSegment(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int segStart,
        int segEnd,
        byte targetDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        HashSet<int> ppOrNumTokens)
    {
        // Case A: Explicit Predicative Copula Cue (це, оце, то, ото, ось, значить) — § 161.I.3
        for (int i = segStart; i <= segEnd; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word ||
                GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth != targetDepth)
            {
                continue;
            }

            PunctuationTokenFlags f = GetFlags(flagsByToken, tok.DocumentIndex);
            if ((f & PunctuationTokenFlags.IsPredicativeCopulaCue) == 0 || ppOrNumTokens.Contains(tok.DocumentIndex))
                continue;

            int subjDoc = FindEquationSubjectLeft(tokens, segStart, i - 1, targetDepth, flagsByToken, delimiterContextsByToken, ppOrNumTokens, out bool subjIsInf);
            if (subjDoc < 0)
                continue;

            int predDoc = FindEquationPredicateRight(tokens, i + 1, segEnd, targetDepth, flagsByToken, delimiterContextsByToken, ppOrNumTokens, allowPpPredicate: false, out bool predIsInf);
            if (predDoc < 0)
                continue;

            PredicateNucleusKind kind = subjIsInf || predIsInf
                ? PredicateNucleusKind.ZeroCopulaInfinitive
                : PredicateNucleusKind.ZeroCopulaNominal;

            return new PredicateNucleus(
                0,
                sentence.SentenceIndex,
                kind,
                HeadTokenDocIndex: predDoc,
                AuxiliaryTokenDocIndex: tok.DocumentIndex,
                SubjectTokenDocIndex: subjDoc,
                SpanStartTokenDocIndex: subjDoc,
                SpanEndTokenDocIndex: predDoc,
                CoordinatedWithNucleusIndex: -1,
                SharesSubjectWithPrevious: false);
        }

        // Case B & C: Infinitive or Nominal Equation (with or without explicit '—')
        int dashLocalIdx = -1;
        for (int i = segStart; i <= segEnd; i++)
        {
            if (GetDelimiterContext(delimiterContextsByToken, tokens[i].DocumentIndex).NestingDepth == targetDepth &&
                (GetFlags(flagsByToken, tokens[i].DocumentIndex) & PunctuationTokenFlags.IsEmOrEnDash) != 0)
            {
                dashLocalIdx = i;
                break;
            }
        }

        if (dashLocalIdx > segStart && dashLocalIdx < segEnd)
        {
            int leftSubj = FindEquationSubjectLeft(tokens, segStart, dashLocalIdx - 1, targetDepth, flagsByToken, delimiterContextsByToken, ppOrNumTokens, out bool leftIsInf);
            int rightPred = FindEquationPredicateRight(tokens, dashLocalIdx + 1, segEnd, targetDepth, flagsByToken, delimiterContextsByToken, ppOrNumTokens, allowPpPredicate: true, out bool rightIsInf);

            if (leftSubj >= 0 && rightPred >= 0)
            {
                PredicateNucleusKind kind = leftIsInf || rightIsInf
                    ? PredicateNucleusKind.ZeroCopulaInfinitive
                    : PredicateNucleusKind.ZeroCopulaNominal;

                return new PredicateNucleus(
                    0,
                    sentence.SentenceIndex,
                    kind,
                    HeadTokenDocIndex: rightPred,
                    AuxiliaryTokenDocIndex: tokens[dashLocalIdx].DocumentIndex,
                    SubjectTokenDocIndex: leftSubj,
                    SpanStartTokenDocIndex: leftSubj,
                    SpanEndTokenDocIndex: rightPred,
                    CoordinatedWithNucleusIndex: -1,
                    SharesSubjectWithPrevious: false);
            }
        }

        // Case B/C without explicit dash (e.g., "Київ столиця України.", "Серце не камінь.", "Це наша хата.")
        return TryMatchUnpunctuatedZeroCopula(
            sentence,
            tokens,
            segStart,
            segEnd,
            targetDepth,
            flagsByToken,
            delimiterContextsByToken,
            candidatesByToken,
            packedByToken,
            ppOrNumTokens);
    }

    private static PredicateNucleus? TryMatchUnpunctuatedZeroCopula(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int segStart,
        int segEnd,
        byte targetDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        HashSet<int> ppOrNumTokens)
    {
        int firstInfLocal = -1;
        int firstNomLocal = -1;

        for (int i = segStart; i <= segEnd; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word ||
                GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth != targetDepth)
            {
                continue;
            }

            int docIdx = tok.DocumentIndex;
            PunctuationTokenFlags f = GetFlags(flagsByToken, docIdx);

            if ((f & PunctuationTokenFlags.IsInfinitive) != 0 && firstInfLocal < 0)
            {
                firstInfLocal = i;
                continue;
            }

            if (ppOrNumTokens.Contains(docIdx))
                continue;

            bool isSubjNom = (f & (PunctuationTokenFlags.IsNominativeNoun | PunctuationTokenFlags.IsPersonalPronoun | PunctuationTokenFlags.IsNumeral)) != 0 ||
                             string.Equals(tok.NormalizedText, "це", StringComparison.Ordinal);

            if (isSubjNom && firstNomLocal < 0 && !HasPrepositionImmediatelyBefore(tokens, i, targetDepth, delimiterContextsByToken, candidatesByToken))
                firstNomLocal = i;
        }

        if (firstInfLocal >= 0)
        {
            int secondPredDoc = FindEquationPredicateRight(tokens, firstInfLocal + 1, segEnd, targetDepth, flagsByToken, delimiterContextsByToken, ppOrNumTokens, allowPpPredicate: false, out _);
            int secondInfLocal = secondPredDoc - sentence.TokenStartIndex;
            if (secondPredDoc >= 0 && secondPredDoc != tokens[firstInfLocal].DocumentIndex && !HasWordBetween(tokens, firstInfLocal, secondInfLocal, "та") && !HasWordBetween(tokens, firstInfLocal, secondInfLocal, "і") && !HasWordBetween(tokens, firstInfLocal, secondInfLocal, "й"))
            {
                int firstDoc = tokens[firstInfLocal].DocumentIndex;
                return new PredicateNucleus(
                    0,
                    sentence.SentenceIndex,
                    PredicateNucleusKind.ZeroCopulaInfinitive,
                    HeadTokenDocIndex: secondPredDoc,
                    AuxiliaryTokenDocIndex: -1,
                    SubjectTokenDocIndex: firstDoc,
                    SpanStartTokenDocIndex: firstDoc,
                    SpanEndTokenDocIndex: secondPredDoc,
                    CoordinatedWithNucleusIndex: -1,
                    SharesSubjectWithPrevious: false);
            }
        }

        if (firstNomLocal >= 0)
        {
            Token leftTok = tokens[firstNomLocal];
            int leftDoc = leftTok.DocumentIndex;
            int rightPredDoc = FindSecondNominalPredicateWithoutDash(
                tokens,
                firstNomLocal,
                segEnd,
                targetDepth,
                flagsByToken,
                delimiterContextsByToken,
                packedByToken,
                ppOrNumTokens);

            if (rightPredDoc >= 0)
            {
                return new PredicateNucleus(
                    0,
                    sentence.SentenceIndex,
                    PredicateNucleusKind.ZeroCopulaNominal,
                    HeadTokenDocIndex: rightPredDoc,
                    AuxiliaryTokenDocIndex: -1,
                    SubjectTokenDocIndex: leftDoc,
                    SpanStartTokenDocIndex: leftDoc,
                    SpanEndTokenDocIndex: rightPredDoc,
                    CoordinatedWithNucleusIndex: -1,
                    SharesSubjectWithPrevious: false);
            }
        }

        return null;
    }

    private static int FindSecondNominalPredicateWithoutDash(
        IReadOnlyList<Token> tokens,
        int leftNomLocalIdx,
        int segEnd,
        byte targetDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        PackedUkTag[][] packedByToken,
        HashSet<int> ppOrNumTokens)
    {
        for (int i = leftNomLocalIdx + 1; i <= segEnd; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word ||
                GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth != targetDepth)
            {
                continue;
            }

            int docIdx = tok.DocumentIndex;
            if (ppOrNumTokens.Contains(docIdx))
                continue;

            PunctuationTokenFlags f = GetFlags(flagsByToken, docIdx);

            // Protect "професор Іван Петренко", "ріка Дніпро" (appositive proper names without dash)
            if ((f & PunctuationTokenFlags.IsProperNounCandidate) != 0)
                continue;

            bool isPredNom = (f & (PunctuationTokenFlags.IsNominativeNoun | PunctuationTokenFlags.IsNumeral)) != 0;
            if (!isPredNom)
                continue;
            if (HasWordBetween(tokens, leftNomLocalIdx, i, "та") || HasWordBetween(tokens, leftNomLocalIdx, i, "і") || HasWordBetween(tokens, leftNomLocalIdx, i, "й"))
                continue;

            // Avoid splitting a compound numeral like "двадцять п'ять" when both are numerals without 'і'
            if ((GetFlags(flagsByToken, tokens[leftNomLocalIdx].DocumentIndex) & PunctuationTokenFlags.IsNumeral) != 0 &&
                (f & PunctuationTokenFlags.IsNumeral) != 0 &&
                !HasWordBetween(tokens, leftNomLocalIdx, i, "і"))
            {
                continue;
            }

            // Do not mistake Genitive/Oblique secondary readings or adjective modifiers for distinct Nominative predicate
            if (IsStrictlyAdjectiveOrObliqueOnly(packedByToken, docIdx) && (f & PunctuationTokenFlags.IsNumeral) == 0)
                continue;

            // If this noun is immediately followed by a ProperNoun (e.g. "професор Іван"), it's an appositive title
            int nextWord = FindNextSignificantLocalAtSameDepth(tokens, i + 1, targetDepth, delimiterContextsByToken);
            if (nextWord > i &&
                (GetFlags(flagsByToken, tokens[nextWord].DocumentIndex) & (PunctuationTokenFlags.IsProperNounCandidate | PunctuationTokenFlags.IsNominativeNoun)) == (PunctuationTokenFlags.IsProperNounCandidate | PunctuationTokenFlags.IsNominativeNoun))
            {
                continue;
            }

            return docIdx;
        }

        return -1;
    }

    private void ResolveSubjectsAndCompoundCoordination(
        Sentence sentence,
        List<PredicateNucleus> nuclei,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        HashSet<int> ppOrNumTokens,
        IReadOnlyList<SyntacticChunk> chunks)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;

        // Pass 2B.1: Re-index sequentially & resolve local subjects for Verb nuclei
        for (int n = 0; n < nuclei.Count; n++)
        {
            PredicateNucleus curr = nuclei[n] with { NucleusIndex = n };

            if (curr.Kind is PredicateNucleusKind.FiniteVerb or PredicateNucleusKind.ImperativeVerb &&
                curr.SubjectTokenDocIndex < 0)
            {
                int prevBoundaryDoc = ResolvePreviousNucleusBoundaryDoc(nuclei, n, GetDelimiterContext(delimiterContextsByToken, curr.HeadTokenDocIndex).NestingDepth, delimiterContextsByToken);
                int nextBoundaryDoc = ResolveNextNucleusBoundaryDoc(nuclei, n, GetDelimiterContext(delimiterContextsByToken, curr.HeadTokenDocIndex).NestingDepth, delimiterContextsByToken);

                int resolvedSubj = ResolveLocalVerbSubject(
                    sentence,
                    curr,
                    prevBoundaryDoc,
                    nextBoundaryDoc,
                    flagsByToken,
                    delimiterContextsByToken,
                    candidatesByToken,
                    packedByToken,
                    ppOrNumTokens,
                    chunks);

                curr = curr with { SubjectTokenDocIndex = resolvedSubj };
            }

            nuclei[n] = curr;
        }

        // Pass 2B.2: Link adjacent same-depth predicates coordinated by і/й/та/або/чи sharing the same Subject
        for (int n = 1; n < nuclei.Count; n++)
        {
            PredicateNucleus curr = nuclei[n];
            if (curr.Kind is not (PredicateNucleusKind.FiniteVerb or PredicateNucleusKind.ImperativeVerb))
                continue;

            byte currDepth = GetDelimiterContext(delimiterContextsByToken, curr.HeadTokenDocIndex).NestingDepth;
            int prevSameDepthIdx = FindPreviousNucleusAtSameDepth(nuclei, n, currDepth, delimiterContextsByToken);
            if (prevSameDepthIdx < 0)
                continue;

            PredicateNucleus prev = nuclei[prevSameDepthIdx];
            if (prev.Kind is not (PredicateNucleusKind.FiniteVerb or PredicateNucleusKind.ImperativeVerb))
                continue;

            // If curr already has its OWN local subject in its clause segment, it is a distinct clause!
            if (curr.SubjectTokenDocIndex >= 0)
                continue;

            if (!HasCoordinatingJunctionBetween(
                    tokens,
                    sentence.TokenStartIndex,
                    prev.SpanEndTokenDocIndex,
                    curr.SpanStartTokenDocIndex,
                    currDepth,
                    flagsByToken,
                    delimiterContextsByToken))
            {
                continue;
            }

            if (prev.SubjectTokenDocIndex >= 0)
            {
                if (DoesSubjectUnifyWithVerb(
                        prev.SubjectTokenDocIndex,
                        curr.HeadTokenDocIndex,
                        tokens,
                        sentence.TokenStartIndex,
                        flagsByToken,
                        packedByToken,
                        candidatesByToken,
                        ppOrNumTokens,
                        chunks))
                {
                    nuclei[n] = curr with
                    {
                        CoordinatedWithNucleusIndex = prev.NucleusIndex,
                        SharesSubjectWithPrevious = true,
                        SubjectTokenDocIndex = prev.SubjectTokenDocIndex
                    };
                }
            }
            else if (ProDropVerbsAgree(packedByToken, prev.HeadTokenDocIndex, curr.HeadTokenDocIndex))
            {
                nuclei[n] = curr with
                {
                    CoordinatedWithNucleusIndex = prev.NucleusIndex,
                    SharesSubjectWithPrevious = true
                };
            }
        }
    }

    private int ResolveLocalVerbSubject(
        Sentence sentence,
        PredicateNucleus verbNucleus,
        int prevBoundaryDoc,
        int nextBoundaryDoc,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        HashSet<int> ppOrNumTokens,
        IReadOnlyList<SyntacticChunk> chunks)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        int baseIdx = sentence.TokenStartIndex;
        int verbLocal = verbNucleus.SpanStartTokenDocIndex - baseIdx;
        int verbHeadDoc = verbNucleus.HeadTokenDocIndex;
        byte targetDepth = GetDelimiterContext(delimiterContextsByToken, verbHeadDoc).NestingDepth;

        // 1. Check SyntacticChunk VP binding from UkrainianShallowChunker first
        for (int c = 0; c < chunks.Count; c++)
        {
            SyntacticChunk ch = chunks[c];
            if (ch.Kind == SyntacticChunkKind.VerbPhrase &&
                ch.HeadTokenDocIndex == verbHeadDoc &&
                ch.GovernorTokenDocIndex != verbHeadDoc &&
                !ppOrNumTokens.Contains(ch.GovernorTokenDocIndex) &&
                GetDelimiterContext(delimiterContextsByToken, ch.GovernorTokenDocIndex).NestingDepth == targetDepth)
            {
                PunctuationTokenFlags govFlags = GetFlags(flagsByToken, ch.GovernorTokenDocIndex);
                if ((govFlags & (PunctuationTokenFlags.IsNominativeNoun | PunctuationTokenFlags.IsPersonalPronoun)) != 0)
                    return ch.GovernorTokenDocIndex;
            }
        }

        // 2. Scan backward in local same-depth clause span (jumping over enclosed balanced parentheticals)
        int minLocal = prevBoundaryDoc >= 0 ? Math.Max(0, prevBoundaryDoc - baseIdx + 1) : 0;
        for (int i = verbLocal - 1; i >= minLocal; i--)
        {
            Token tok = tokens[i];
            int docIdx = tok.DocumentIndex;
            TokenDelimiterContext ctx = GetDelimiterContext(delimiterContextsByToken, docIdx);

            if (ctx.NestingDepth > targetDepth)
                continue;

            if (ctx.NestingDepth < targetDepth)
                break;

            if (tok.Kind == TokenKind.Punctuation && tok.Text is "," or ";" or ":" or "—")
                break;

            if (tok.Kind != TokenKind.Word)
                continue;

            PunctuationTokenFlags f = GetFlags(flagsByToken, docIdx);
            if ((f & (PunctuationTokenFlags.IsSubordinatingConjunction |
                      PunctuationTokenFlags.IsCoordinatingAdversative |
                      PunctuationTokenFlags.IsCoordinatingCopulative |
                      PunctuationTokenFlags.IsCoordinatingDisjunctive)) != 0)
            {
                if ((f & PunctuationTokenFlags.IsRelativeConnective) == 0)
                    break;
            }

            if (ppOrNumTokens.Contains(docIdx))
                continue;

            if ((f & (PunctuationTokenFlags.IsNominativeNoun | PunctuationTokenFlags.IsPersonalPronoun | PunctuationTokenFlags.IsRelativeConnective)) != 0 &&
                DoesSubjectUnifyWithVerb(docIdx, verbHeadDoc, tokens, baseIdx, flagsByToken, packedByToken, candidatesByToken, ppOrNumTokens, chunks))
            {
                return docIdx;
            }

            if ((f & (PunctuationTokenFlags.IsSubordinatingConjunction | PunctuationTokenFlags.IsRelativeConnective)) != 0)
                break;
        }

        // 3. OVS post-verbal subject check ("У лісі ростуть дерева", "Прийшла весна")
        int verbEndLocal = verbNucleus.SpanEndTokenDocIndex - baseIdx;
        int maxLocal = nextBoundaryDoc >= 0 ? Math.Min(tokens.Count - 1, nextBoundaryDoc - baseIdx - 1) : tokens.Count - 1;

        for (int i = verbEndLocal + 1; i <= maxLocal; i++)
        {
            Token tok = tokens[i];
            int docIdx = tok.DocumentIndex;
            TokenDelimiterContext ctx = GetDelimiterContext(delimiterContextsByToken, docIdx);

            if (ctx.NestingDepth > targetDepth)
                continue;

            if (ctx.NestingDepth < targetDepth)
                break;

            if (tok.Kind == TokenKind.Punctuation && tok.Text is "," or ";" or ":" or "—")
                break;

            if (tok.Kind != TokenKind.Word)
                continue;

            PunctuationTokenFlags f = GetFlags(flagsByToken, docIdx);
            if ((f & (PunctuationTokenFlags.IsSubordinatingConjunction |
                      PunctuationTokenFlags.IsCoordinatingAdversative |
                      PunctuationTokenFlags.IsCoordinatingCopulative |
                      PunctuationTokenFlags.IsCoordinatingDisjunctive)) != 0)
            {
                break;
            }

            if (ppOrNumTokens.Contains(docIdx))
                continue;

            if ((f & (PunctuationTokenFlags.IsNominativeNoun | PunctuationTokenFlags.IsPersonalPronoun)) != 0 &&
                IsPureOrAnimateNominative(packedByToken, docIdx) &&
                DoesSubjectUnifyWithVerb(docIdx, verbHeadDoc, tokens, baseIdx, flagsByToken, packedByToken, candidatesByToken, ppOrNumTokens, chunks))
            {
                return docIdx;
            }
        }

        return -1;
    }

    private bool DoesSubjectUnifyWithVerb(
        int subjectDocIdx,
        int verbDocIdx,
        IReadOnlyList<Token> tokens,
        int baseDocIdx,
        PunctuationTokenFlags[] flagsByToken,
        PackedUkTag[][] packedByToken,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        HashSet<int> ppOrNumTokens,
        IReadOnlyList<SyntacticChunk> chunks)
    {
        if ((uint)verbDocIdx >= (uint)packedByToken.Length)
            return false;

        PackedUkTag[] verbTags = packedByToken[verbDocIdx] ?? [];
        if (verbTags.Length == 0)
            return true;

        int subjLocal = subjectDocIdx - baseDocIdx;
        if ((uint)subjLocal < (uint)tokens.Count &&
            _agreementProfile is not null)
        {
            string subjNorm = UkrainianWordNormalizer.NormalizeForLexicon(tokens[subjLocal].NormalizedText);
            if (_agreementProfile.PersonalPronouns.TryGetValue(subjNorm, out PronounSubjectInfo? pronInfo))
            {
                for (int v = 0; v < verbTags.Length; v++)
                {
                    if (MorphBitmaskCodec.UnifySubjectVerb(default, verbTags[v], pronInfo) ||
                        (!verbTags[v].IsFiniteVerb && verbTags[v].Pos == PartOfSpeech.Verb))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        // Coordinated singular subjects ("Іван і Марія зайшли") match Plural verbs
        if (IsCoordinatedPluralSubject(tokens, subjLocal, flagsByToken, ppOrNumTokens, chunks, verbDocIdx) &&
            HasVerbNumber(verbTags, NumberMask.Plural))
        {
            return true;
        }

        PackedUkTag[] subjTags = (uint)subjectDocIdx < (uint)packedByToken.Length
            ? packedByToken[subjectDocIdx] ?? []
            : [];
        if (subjTags.Length == 0)
            return true;

        for (int s = 0; s < subjTags.Length; s++)
        {
            if (subjTags[s].Pos is not (PartOfSpeech.Noun or PartOfSpeech.Pronoun or PartOfSpeech.Numeral) ||
                (subjTags[s].Cases & CaseMask.Nominative) == CaseMask.None)
            {
                continue;
            }

            for (int v = 0; v < verbTags.Length; v++)
            {
                if (MorphBitmaskCodec.UnifySubjectVerb(subjTags[s], verbTags[v]))
                    return true;

                // Imperative verbs (Tense == None, Person == 2) unify with 2nd person or Vocative/Nominative
                if (!verbTags[v].IsFiniteVerb && verbTags[v].Pos == PartOfSpeech.Verb)
                    return true;
            }
        }

        // Check relative pronoun "що" / "хто" (Nominative singular/plural invariant)
        if ((GetFlags(flagsByToken, subjectDocIdx) & PunctuationTokenFlags.IsRelativeConnective) != 0 &&
            (uint)subjectDocIdx < (uint)candidatesByToken.Length)
        {
            IReadOnlyList<MorphologicalEntry> entries = candidatesByToken[subjectDocIdx] ?? [];
            for (int e = 0; e < entries.Count; e++)
            {
                if (entries[e].Lemma is "що" or "хто")
                    return true;
            }
        }

        return false;
    }

    private static bool IsCoordinatedPluralSubject(
        IReadOnlyList<Token> tokens,
        int subjLocal,
        PunctuationTokenFlags[] flagsByToken,
        HashSet<int> ppOrNumTokens,
        IReadOnlyList<SyntacticChunk> chunks,
        int verbDocIdx)
    {
        for (int c = 0; c < chunks.Count; c++)
        {
            if (chunks[c].Kind == SyntacticChunkKind.VerbPhrase &&
                chunks[c].HeadTokenDocIndex == verbDocIdx &&
                chunks[c].PrecededByCoordinatingConjunction)
            {
                return true;
            }
        }

        bool sawCoord = false;
        for (int i = subjLocal - 1; i >= 0; i--)
        {
            Token tok = tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;

            if (tok.Kind != TokenKind.Word)
                break;

            PunctuationTokenFlags f = GetFlags(flagsByToken, tok.DocumentIndex);
            if (!sawCoord)
            {
                if ((f & (PunctuationTokenFlags.IsCoordinatingCopulative | PunctuationTokenFlags.IsCoordinatingDisjunctive)) != 0)
                {
                    sawCoord = true;
                    continue;
                }

                break;
            }

            return !ppOrNumTokens.Contains(tok.DocumentIndex) &&
                   (f & (PunctuationTokenFlags.IsNominativeNoun | PunctuationTokenFlags.IsPersonalPronoun)) != 0;
        }

        return false;
    }

    private static bool ProDropVerbsAgree(PackedUkTag[][] packedByToken, int prevVerbDoc, int currVerbDoc)
    {
        if ((uint)prevVerbDoc >= (uint)packedByToken.Length || (uint)currVerbDoc >= (uint)packedByToken.Length)
            return false;

        PackedUkTag[] prevTags = packedByToken[prevVerbDoc] ?? [];
        PackedUkTag[] currTags = packedByToken[currVerbDoc] ?? [];
        if (prevTags.Length == 0 || currTags.Length == 0)
            return true;

        for (int a = 0; a < prevTags.Length; a++)
        {
            PackedUkTag p = prevTags[a];
            if (p.Pos != PartOfSpeech.Verb)
                continue;

            for (int b = 0; b < currTags.Length; b++)
            {
                PackedUkTag c = currTags[b];
                if (c.Pos != PartOfSpeech.Verb)
                    continue;

                if (p.Number != NumberMask.None && c.Number != NumberMask.None && (p.Number & c.Number) == NumberMask.None)
                    continue;

                if (p.Tense == TenseMask.Past && c.Tense == TenseMask.Past)
                {
                    if (p.Number == NumberMask.Singular &&
                        p.Gender != GenderMask.None &&
                        c.Gender != GenderMask.None &&
                        (p.Gender & c.Gender) == GenderMask.None)
                    {
                        continue;
                    }

                    return true;
                }

                if (p.Person != PersonMask.None && c.Person != PersonMask.None && (p.Person & c.Person) != PersonMask.None)
                    return true;
            }
        }

        return false;
    }

    private static bool HasCoordinatingJunctionBetween(
        IReadOnlyList<Token> tokens,
        int baseDocIdx,
        int prevEndDocIdx,
        int currStartDocIdx,
        byte targetDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        int startLocal = Math.Max(0, prevEndDocIdx - baseDocIdx + 1);
        int endLocal = Math.Min(tokens.Count - 1, currStartDocIdx - baseDocIdx - 1);
        bool sawCoordinating = false;

        for (int i = startLocal; i <= endLocal; i++)
        {
            Token tok = tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;

            if (GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth != targetDepth)
                continue;

            if (tok.Kind == TokenKind.Punctuation)
            {
                if (tok.Text is ";" or ":" or "—")
                    return false;

                continue;
            }

            if (tok.Kind == TokenKind.Word)
            {
                PunctuationTokenFlags f = GetFlags(flagsByToken, tok.DocumentIndex);
                if ((f & (PunctuationTokenFlags.IsSubordinatingConjunction | PunctuationTokenFlags.IsCoordinatingAdversative)) != 0)
                    return false;

                if ((f & (PunctuationTokenFlags.IsCoordinatingCopulative | PunctuationTokenFlags.IsCoordinatingDisjunctive)) != 0)
                    sawCoordinating = true;
            }
        }

        return sawCoordinating;
    }

    private bool IsVerbNucleusCandidate(
        IReadOnlyList<Token> tokens,
        int localIdx,
        int docIdx,
        PunctuationTokenFlags flags,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        HashSet<int> ppOrNumTokens)
    {
        if ((flags & (PunctuationTokenFlags.IsFiniteVerb | PunctuationTokenFlags.IsImperativeCandidate)) == 0)
            return false;

        if (ppOrNumTokens.Contains(docIdx))
            return false;

        PackedUkTag[] packed = (uint)docIdx < (uint)packedByToken.Length ? packedByToken[docIdx] ?? [] : [];
        if (packed.Length == 0)
            return true;

        bool hasFinite = false;
        bool hasImperative = false;
        bool hasNonVerbReading = false;

        for (int i = 0; i < packed.Length; i++)
        {
            if (packed[i].Pos == PartOfSpeech.Verb)
            {
                if (packed[i].IsFiniteVerb)
                    hasFinite = true;
                else if (packed[i].Person != PersonMask.None || packed[i].Number != NumberMask.None)
                    hasImperative = true;
            }
            else
            {
                hasNonVerbReading = true;
            }
        }

        if (hasFinite)
            return true;

        if (!hasImperative)
            return false;

        // Disambiguate homonymous imperative vs noun/numeral ("три" = 3 vs "три моркву")
        if (!hasNonVerbReading)
            return true;

        if (localIdx == 0)
            return true;

        // Preceded by "не" or comma/dash/start of quote -> likely imperative ("Не забудь...", "— Стій!")
        for (int k = localIdx - 1; k >= 0; k--)
        {
            Token prev = tokens[k];
            if (prev.IsWhitespaceOrNewLine)
                continue;

            return (prev.Kind == TokenKind.Word && string.Equals(prev.NormalizedText, "не", StringComparison.Ordinal)) ||
                   (prev.Kind == TokenKind.Punctuation && prev.Text is "," or "—" or ":" or "«" or "„");
        }

        return false;
    }

    private static bool IsFiniteAfterDisambiguation(
        int docIdx,
        PunctuationTokenFlags flags,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken)
    {
        if ((uint)docIdx < (uint)packedByToken.Length && packedByToken[docIdx] is { Length: > 0 } packed)
        {
            for (int i = 0; i < packed.Length; i++)
            {
                if (packed[i].IsFiniteVerb)
                    return true;
            }

            return false;
        }

        return (flags & PunctuationTokenFlags.IsFiniteVerb) != 0;
    }

    private static bool IsCopularZeroEquationCue(
        IReadOnlyList<Token> tokens,
        int localIdx,
        PunctuationTokenFlags flags,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        if ((flags & PunctuationTokenFlags.IsPredicativeCopulaCue) == 0 ||
            !string.Equals(tokens[localIdx].NormalizedText, "значить", StringComparison.Ordinal))
        {
            return false;
        }

        byte depth = GetDelimiterContext(delimiterContextsByToken, tokens[localIdx].DocumentIndex).NestingDepth;
        int prevSig = FindPreviousSignificantLocalAtSameDepth(tokens, localIdx - 1, depth, delimiterContextsByToken);
        if (prevSig < 0)
            return false;

        PunctuationTokenFlags prevFlags = GetFlags(flagsByToken, tokens[prevSig].DocumentIndex);
        return (prevFlags & (PunctuationTokenFlags.IsEmOrEnDash | PunctuationTokenFlags.IsInfinitive)) != 0;
    }

    private static bool IsCommaIsolatedAmbiguousParenthetical(
        IReadOnlyList<Token> tokens,
        int localIdx,
        PunctuationTokenFlags flags,
        byte depth,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        if ((flags & PunctuationTokenFlags.IsParentheticalAmbiguous) == 0)
            return false;

        int prevSig = FindPreviousSignificantLocalAtSameDepth(tokens, localIdx - 1, depth, delimiterContextsByToken);
        int nextSig = FindNextSignificantLocalAtSameDepth(tokens, localIdx + 1, depth, delimiterContextsByToken);

        bool leftBoundary = prevSig < 0 ||
                            (tokens[prevSig].Kind == TokenKind.Punctuation && tokens[prevSig].Text is "," or "—" or ";" or "(");
        bool rightBoundary = nextSig >= 0 &&
                             tokens[nextSig].Kind == TokenKind.Punctuation &&
                             tokens[nextSig].Text is "," or "—";

        return leftBoundary && rightBoundary;
    }

    private static bool SegmentContainsFiniteNucleus(
        IReadOnlyList<Token> tokens,
        int targetLocalIdx,
        byte targetDepth,
        List<PredicateNucleus> nuclei,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        int segStartDoc = tokens[0].DocumentIndex;
        for (int i = targetLocalIdx - 1; i >= 0; i--)
        {
            Token t = tokens[i];
            if (GetDelimiterContext(delimiterContextsByToken, t.DocumentIndex).NestingDepth != targetDepth)
                continue;

            if ((t.Kind == TokenKind.Punctuation && t.Text is "," or ";" or ":" or "—") ||
                (GetFlags(flagsByToken, t.DocumentIndex) &
                 (PunctuationTokenFlags.IsSubordinatingConjunction |
                  PunctuationTokenFlags.IsCoordinatingAdversative |
                  PunctuationTokenFlags.IsCoordinatingCopulative |
                  PunctuationTokenFlags.IsCoordinatingDisjunctive)) != 0)
            {
                segStartDoc = t.DocumentIndex + 1;
                break;
            }
        }

        int segEndDoc = tokens[^1].DocumentIndex;
        for (int i = targetLocalIdx + 1; i < tokens.Count; i++)
        {
            Token t = tokens[i];
            if (GetDelimiterContext(delimiterContextsByToken, t.DocumentIndex).NestingDepth != targetDepth)
                continue;

            if ((t.Kind == TokenKind.Punctuation && t.Text is "," or ";" or ":" or "—") ||
                (GetFlags(flagsByToken, t.DocumentIndex) &
                 (PunctuationTokenFlags.IsSubordinatingConjunction |
                  PunctuationTokenFlags.IsCoordinatingAdversative |
                  PunctuationTokenFlags.IsCoordinatingCopulative |
                  PunctuationTokenFlags.IsCoordinatingDisjunctive)) != 0)
            {
                segEndDoc = t.DocumentIndex - 1;
                break;
            }
        }

        for (int n = 0; n < nuclei.Count; n++)
        {
            PredicateNucleus nuc = nuclei[n];
            if (GetDelimiterContext(delimiterContextsByToken, nuc.HeadTokenDocIndex).NestingDepth == targetDepth &&
                nuc.HeadTokenDocIndex >= segStartDoc &&
                nuc.HeadTokenDocIndex <= segEndDoc)
            {
                return true;
            }
        }

        return false;
    }

    private static bool RangeContainsAnyNucleus(
        IReadOnlyList<Token> tokens,
        int segStart,
        int segEnd,
        byte targetDepth,
        TokenDelimiterContext[] delimiterContextsByToken,
        List<PredicateNucleus> nuclei)
    {
        int startDoc = tokens[segStart].DocumentIndex;
        int endDoc = tokens[segEnd].DocumentIndex;

        for (int n = 0; n < nuclei.Count; n++)
        {
            int headDoc = nuclei[n].HeadTokenDocIndex;
            if (headDoc >= startDoc &&
                headDoc <= endDoc &&
                GetDelimiterContext(delimiterContextsByToken, headDoc).NestingDepth == targetDepth)
            {
                return true;
            }
        }

        return false;
    }

    private static int FindEquationSubjectLeft(
        IReadOnlyList<Token> tokens,
        int segStart,
        int maxLocal,
        byte targetDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        HashSet<int> ppOrNumTokens,
        out bool isInfinitiveSubject)
    {
        isInfinitiveSubject = false;
        int fallbackNomDoc = -1;

        for (int i = maxLocal; i >= segStart; i--)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word ||
                GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth != targetDepth)
            {
                continue;
            }

            int docIdx = tok.DocumentIndex;
            PunctuationTokenFlags f = GetFlags(flagsByToken, docIdx);

            if ((f & PunctuationTokenFlags.IsInfinitive) != 0)
            {
                isInfinitiveSubject = true;
                return docIdx;
            }

            if (ppOrNumTokens.Contains(docIdx))
                continue;

            if ((f & (PunctuationTokenFlags.IsNominativeNoun | PunctuationTokenFlags.IsPersonalPronoun | PunctuationTokenFlags.IsNumeral)) != 0)
            {
                if (fallbackNomDoc < 0)
                    fallbackNomDoc = docIdx;
            }
        }

        return fallbackNomDoc;
    }

    private static int FindEquationPredicateRight(
        IReadOnlyList<Token> tokens,
        int minLocal,
        int segEnd,
        byte targetDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        HashSet<int> ppOrNumTokens,
        bool allowPpPredicate,
        out bool isInfinitivePredicate)
    {
        isInfinitivePredicate = false;
        int firstNonPrepPredDoc = -1;
        int firstAnyFallbackDoc = -1;

        for (int i = minLocal; i <= segEnd; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word ||
                GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth != targetDepth)
            {
                continue;
            }

            int docIdx = tok.DocumentIndex;
            PunctuationTokenFlags f = GetFlags(flagsByToken, docIdx);

            if ((f & PunctuationTokenFlags.IsInfinitive) != 0)
            {
                isInfinitivePredicate = true;
                return docIdx;
            }

            if (ppOrNumTokens.Contains(docIdx))
            {
                if (allowPpPredicate && firstAnyFallbackDoc < 0 && (f & PunctuationTokenFlags.IsNominativeNoun) != 0)
                    firstAnyFallbackDoc = docIdx;
                continue;
            }

            if ((f & (PunctuationTokenFlags.IsNominativeNoun | PunctuationTokenFlags.IsNumeral)) != 0)
            {
                if (firstNonPrepPredDoc < 0)
                    firstNonPrepPredDoc = docIdx;
            }

            if (allowPpPredicate && firstAnyFallbackDoc < 0)
                firstAnyFallbackDoc = docIdx;
        }

        return firstNonPrepPredDoc >= 0 ? firstNonPrepPredDoc : firstAnyFallbackDoc;
    }

    private static HashSet<int> BuildSuppressedIdiomTokenSet(IReadOnlyList<MweMatch> mweMatches)
    {
        var suppressed = new HashSet<int>();
        for (int i = 0; i < mweMatches.Count; i++)
        {
            MweMatch match = mweMatches[i];
            if (match.Kind != MweKind.NonCommaIdiom || match.InternalCommaDocIndex >= 0)
                continue;

            // Keep StartTokenDocIndex for verb-headed idioms (e.g., "роби" in "роби що хочеш", "будь" in "будь що буде")
            for (int docIdx = match.StartTokenDocIndex + 1; docIdx <= match.EndTokenDocIndex; docIdx++)
                suppressed.Add(docIdx);
        }

        return suppressed;
    }

    private static HashSet<int> BuildPrepositionalAndNumeralTokenSet(
        IReadOnlyList<Token> tokens,
        IReadOnlyList<SyntacticChunk> chunks)
    {
        var set = new HashSet<int>();
        for (int c = 0; c < chunks.Count; c++)
        {
            SyntacticChunk chunk = chunks[c];
            if (chunk.Kind is not (SyntacticChunkKind.PrepositionalPhrase or SyntacticChunkKind.NumeralPhrase))
                continue;

            for (int m = 0; m < chunk.ModifierTokenDocIndices.Count; m++)
                set.Add(chunk.ModifierTokenDocIndices[m]);

            if (chunk.Kind == SyntacticChunkKind.PrepositionalPhrase && chunk.HeadTokenDocIndex >= 0)
                set.Add(chunk.HeadTokenDocIndex);

            if (chunk.Kind == SyntacticChunkKind.NumeralPhrase && chunk.GovernorTokenDocIndex >= 0)
                set.Add(chunk.GovernorTokenDocIndex);
        }

        return set;
    }

    private bool HasGoalMotionLemma(IReadOnlyList<MorphologicalEntry>? entries)
    {
        if (entries is null || entries.Count == 0)
            return false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is UkMorphologyTag { PartOfSpeech: PartOfSpeech.Verb } &&
                _profile.GoalMotionVerbLemmas.Contains(entries[i].Lemma))
            {
                return true;
            }
        }

        return false;
    }

    private static bool VerbGrammarTraitsMatch(PackedUkTag[] leftTags, PackedUkTag[] rightTags)
    {
        for (int a = 0; a < leftTags.Length; a++)
        {
            PackedUkTag l = leftTags[a];
            if (l.Pos != PartOfSpeech.Verb)
                continue;

            for (int b = 0; b < rightTags.Length; b++)
            {
                PackedUkTag r = rightTags[b];
                if (r.Pos != PartOfSpeech.Verb)
                    continue;

                if (l.Tense != r.Tense)
                    continue;

                if (l.Number != NumberMask.None && r.Number != NumberMask.None && (l.Number & r.Number) == NumberMask.None)
                    continue;

                if (l.Person != PersonMask.None && r.Person != PersonMask.None && (l.Person & r.Person) == PersonMask.None)
                    continue;

                return true;
            }
        }

        return false;
    }

    private static bool IsSuppressedByNonCommaIdiom(
        int docIdx,
        PunctuationTokenFlags flags,
        HashSet<int> suppressedIdiomTokens) =>
        suppressedIdiomTokens.Contains(docIdx) &&
        (flags & PunctuationTokenFlags.InsideNonCommaIdiom) != 0;

    private static bool IsFutureTenseCopula(IReadOnlyList<MorphologicalEntry>? entries)
    {
        if (entries is null)
            return false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is UkMorphologyTag { PartOfSpeech: PartOfSpeech.Verb, Tense: GrammarTense.Future } &&
                string.Equals(entries[i].Lemma, "бути", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSafeAuxiliaryParticle(string normalizedText) =>
        normalizedText is "не" or "б" or "би" or "вже" or "уже" or "завжди" or "ще";

    private static bool HasPrepositionImmediatelyBefore(
        IReadOnlyList<Token> tokens,
        int localIdx,
        byte targetDepth,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken)
    {
        int prev = FindPreviousSignificantLocalAtSameDepth(tokens, localIdx - 1, targetDepth, delimiterContextsByToken);
        if (prev < 0 || tokens[prev].Kind != TokenKind.Word)
            return false;

        int prevDoc = tokens[prev].DocumentIndex;
        IReadOnlyList<MorphologicalEntry> prevCands = (uint)prevDoc < (uint)candidatesByToken.Length
            ? candidatesByToken[prevDoc] ?? []
            : [];

        if (prevCands.Count == 0)
            return false;

        for (int i = 0; i < prevCands.Count; i++)
        {
            if (prevCands[i].Tag is UkMorphologyTag { PartOfSpeech: PartOfSpeech.Preposition })
                return true;
        }

        return false;
    }

    private static bool IsStrictlyAdjectiveOrObliqueOnly(PackedUkTag[][] packedByToken, int docIdx)
    {
        if ((uint)docIdx >= (uint)packedByToken.Length)
            return false;

        PackedUkTag[] tags = packedByToken[docIdx] ?? [];
        if (tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].Pos is PartOfSpeech.Noun or PartOfSpeech.Numeral or PartOfSpeech.Pronoun &&
                (tags[i].Cases & CaseMask.Nominative) != CaseMask.None)
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasWordBetween(IReadOnlyList<Token> tokens, int fromLocal, int toLocal, string targetNormalized)
    {
        for (int i = fromLocal + 1; i < toLocal; i++)
        {
            if (tokens[i].Kind == TokenKind.Word &&
                string.Equals(tokens[i].NormalizedText, targetNormalized, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPureOrAnimateNominative(PackedUkTag[][] packedByToken, int docIdx)
    {
        if ((uint)docIdx >= (uint)packedByToken.Length)
            return false;

        PackedUkTag[] tags = packedByToken[docIdx] ?? [];
        if (tags.Length == 0)
            return true;

        for (int i = 0; i < tags.Length; i++)
        {
            PackedUkTag t = tags[i];
            if (t.Pos is PartOfSpeech.Noun or PartOfSpeech.Pronoun &&
                (t.Cases & CaseMask.Nominative) != CaseMask.None &&
                ((t.Cases & CaseMask.Accusative) == CaseMask.None || t.Animacy == AnimacyMask.Animate))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasVerbNumber(PackedUkTag[] verbTags, NumberMask targetNumber)
    {
        for (int i = 0; i < verbTags.Length; i++)
        {
            if (verbTags[i].Pos == PartOfSpeech.Verb && (verbTags[i].Number & targetNumber) != NumberMask.None)
                return true;
        }

        return false;
    }

    private static int FindPreviousNucleusAtSameDepth(
        List<PredicateNucleus> nuclei,
        int currentIndex,
        byte targetDepth,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        for (int i = currentIndex - 1; i >= 0; i--)
        {
            if (GetDelimiterContext(delimiterContextsByToken, nuclei[i].HeadTokenDocIndex).NestingDepth == targetDepth)
                return i;
        }

        return -1;
    }

    private static int ResolvePreviousNucleusBoundaryDoc(
        List<PredicateNucleus> nuclei,
        int currentIndex,
        byte targetDepth,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        int prevIdx = FindPreviousNucleusAtSameDepth(nuclei, currentIndex, targetDepth, delimiterContextsByToken);
        return prevIdx >= 0 ? nuclei[prevIdx].SpanEndTokenDocIndex : -1;
    }

    private static int ResolveNextNucleusBoundaryDoc(
        List<PredicateNucleus> nuclei,
        int currentIndex,
        byte targetDepth,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        for (int i = currentIndex + 1; i < nuclei.Count; i++)
        {
            if (GetDelimiterContext(delimiterContextsByToken, nuclei[i].HeadTokenDocIndex).NestingDepth == targetDepth)
                return nuclei[i].SpanStartTokenDocIndex;
        }

        return -1;
    }

    private static int FindPreviousSignificantLocalAtSameDepth(
        IReadOnlyList<Token> tokens,
        int fromLocal,
        byte targetDepth,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        for (int i = fromLocal; i >= 0; i--)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;

            byte depth = GetDelimiterContext(delimiterContextsByToken, tokens[i].DocumentIndex).NestingDepth;
            if (depth > targetDepth)
                continue;

            return depth == targetDepth ? i : -1;
        }

        return -1;
    }

    private static int FindNextSignificantLocalAtSameDepth(
        IReadOnlyList<Token> tokens,
        int fromLocal,
        byte targetDepth,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        for (int i = fromLocal; i < tokens.Count; i++)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;

            byte depth = GetDelimiterContext(delimiterContextsByToken, tokens[i].DocumentIndex).NestingDepth;
            if (depth > targetDepth)
                continue;

            return depth == targetDepth ? i : -1;
        }

        return -1;
    }

    private static PunctuationTokenFlags GetFlags(PunctuationTokenFlags[] flagsByToken, int docIdx) =>
        (uint)docIdx < (uint)flagsByToken.Length ? flagsByToken[docIdx] : PunctuationTokenFlags.None;

    private static TokenDelimiterContext GetDelimiterContext(TokenDelimiterContext[] contextsByToken, int docIdx) =>
        (uint)docIdx < (uint)contextsByToken.Length ? contextsByToken[docIdx] : default;
}
