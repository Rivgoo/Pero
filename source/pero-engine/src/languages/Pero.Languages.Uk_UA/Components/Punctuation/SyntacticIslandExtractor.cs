using Pero.Core.Document;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Punctuation;

/// <summary>
/// Pass 3: Linear-time O(N) Syntactic Island Extractor identifying parentheticals, gerundial phrases,
/// participial phrases, vocatives, interjections, response particles, comparative phrases,
/// detached objects, and clarifying phrases with official Правопис 2019 exception guards.
/// </summary>
internal sealed class SyntacticIslandExtractor(PunctuationProfile profile)
{
    private readonly PunctuationProfile _profile = profile;

    public List<PhraseIsland> ExtractIslands(
        Sentence sentence,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MweMatch> mweMatches,
        IReadOnlyList<PredicateNucleus> nuclei,
        PackedUkTag[][] packedByToken,
        IReadOnlyList<SyntacticChunk> chunks)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count == 0)
            return [];

        HashSet<int> nucleusTokens = BuildNucleusTokenSet(nuclei);
        var islands = new List<PhraseIsland>(4);

        for (int i = 0; i < tokens.Count; i++)
        {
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

            if (TryExtractParenthetical(sentence, tokens, i, flags, delimCtx.NestingDepth, flagsByToken, delimiterContextsByToken, islands, out int nextIdx) ||
                TryExtractGerundial(sentence, tokens, i, flags, delimCtx.NestingDepth, flagsByToken, delimiterContextsByToken, nucleusTokens, islands, out nextIdx) ||
                TryExtractParticipial(sentence, tokens, i, flags, delimCtx.NestingDepth, flagsByToken, delimiterContextsByToken, nuclei, nucleusTokens, packedByToken, chunks, islands, out nextIdx) ||
                TryExtractVocative(sentence, tokens, i, flags, delimCtx.NestingDepth, flagsByToken, delimiterContextsByToken, packedByToken, islands, out nextIdx) ||
                TryExtractInterjectionOrResponse(sentence, tokens, i, flags, delimCtx.NestingDepth, flagsByToken, delimiterContextsByToken, islands, out nextIdx) ||
                TryExtractComparative(sentence, tokens, i, flags, delimCtx.NestingDepth, flagsByToken, delimiterContextsByToken, nucleusTokens, islands, out nextIdx) ||
                TryExtractDetachedObjectOrClarifying(sentence, tokens, i, flags, delimCtx.NestingDepth, flagsByToken, delimiterContextsByToken, nucleusTokens, islands, out nextIdx))
            {
                i = nextIdx;
            }
        }

        ApplyParentheticalDetachedAdjacencyGuard(islands, tokens);
        return islands;
    }

    private static bool TryExtractParenthetical(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int index,
        PunctuationTokenFlags flags,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        List<PhraseIsland> islands,
        out int endLocal)
    {
        endLocal = index;
        if ((flags & PunctuationTokenFlags.InsideNonCommaIdiom) != 0)
            return false;

        bool isMultiStrict = (flags & PunctuationTokenFlags.InsideMultiWordParenthetical) != 0;
        bool isStrict = isMultiStrict || (flags & PunctuationTokenFlags.IsParentheticalStrict) != 0;
        bool isAmbiguous = !isStrict && (flags & PunctuationTokenFlags.IsParentheticalAmbiguous) != 0;

        if (!isStrict && !isAmbiguous)
            return false;

        endLocal = isMultiStrict
            ? ExtendFlagRun(tokens, index, baseDepth, flagsByToken, delimiterContextsByToken, PunctuationTokenFlags.InsideMultiWordParenthetical)
            : index;

        // § 158.I.11 Прим. 2: fused conjunction + parenthetical ("а втім", "а отже", "а власне", "і справді")
        bool fusedWithConjunction = IsPrecededByFusedParentheticalConjunction(tokens, index, flagsByToken);

        islands.Add(new PhraseIsland(
            isStrict ? PhraseIslandKind.ParentheticalStrict : PhraseIslandKind.ParentheticalAmbiguous,
            sentence.SentenceIndex,
            index,
            endLocal,
            HeadTokenLocalIndex: index,
            RequiresLeftBoundary: !fusedWithConjunction && HasSignificantWordBefore(tokens, index),
            RequiresRightBoundary: HasSignificantWordAfter(tokens, endLocal),
            IsSuppressedByException: false,
            PravopysRef: isStrict ? "§ 158.I.11" : "§ 158.I.11 прим. 1"));

        return true;
    }

    private bool TryExtractGerundial(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int index,
        PunctuationTokenFlags flags,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        HashSet<int> nucleusTokens,
        List<PhraseIsland> islands,
        out int endLocal)
    {
        endLocal = index;
        if ((flags & PunctuationTokenFlags.IsGerund) == 0 ||
            (flags & PunctuationTokenFlags.InsideNonCommaIdiom) != 0)
        {
            return false;
        }

        int startLocal = ExpandLeftForGerund(tokens, index, baseDepth, flagsByToken, delimiterContextsByToken);
        endLocal = ExpandRightForPhrase(tokens, index, baseDepth, flagsByToken, delimiterContextsByToken, nucleusTokens, maxWords: 8);

        bool isMultiWord = endLocal > startLocal;
        bool suppressed = CheckGerundExceptions(tokens, startLocal, endLocal, index, flags, isMultiWord, baseDepth, flagsByToken, delimiterContextsByToken);

        islands.Add(new PhraseIsland(
            isMultiWord ? PhraseIslandKind.GerundialPhrase : PhraseIslandKind.SingleGerund,
            sentence.SentenceIndex,
            startLocal,
            endLocal,
            HeadTokenLocalIndex: index,
            RequiresLeftBoundary: HasSignificantWordBefore(tokens, startLocal),
            RequiresRightBoundary: HasSignificantWordAfter(tokens, endLocal),
            IsSuppressedByException: suppressed,
            PravopysRef: isMultiWord ? "§ 158.I.15.1" : "§ 158.I.15.2"));

        return true;
    }

    private static bool CheckGerundExceptions(
        IReadOnlyList<Token> tokens,
        int startLocal,
        int endLocal,
        int gerundLocal,
        PunctuationTokenFlags gerundFlags,
        bool isMultiWord,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        // § 158.I.15.2 прим. а: postverbal single adverbialized gerund ("сиділа замислившись", "читати лежачи")
        if (!isMultiWord && (gerundFlags & PunctuationTokenFlags.IsAdverbializedGerund) != 0)
        {
            int prevWord = FindPreviousWordAtSameDepth(tokens, gerundLocal - 1, baseDepth, delimiterContextsByToken);
            if (prevWord >= 0 && (GetFlags(flagsByToken, tokens[prevWord].DocumentIndex) & (PunctuationTokenFlags.IsFiniteVerb | PunctuationTokenFlags.IsInfinitive)) != 0)
                return true;
        }

        // § 158.I.15.2 прим. ґ: preceded by intensifying і/й ("й не знаючи")
        int prevBeforeStart = FindPreviousWordAtSameDepth(tokens, startLocal - 1, baseDepth, delimiterContextsByToken);
        if (prevBeforeStart >= 0 && tokens[prevBeforeStart].NormalizedText is "і" or "й")
        {
            int beforeConj = FindPreviousWordAtSameDepth(tokens, prevBeforeStart - 1, baseDepth, delimiterContextsByToken);
            if (beforeConj >= 0 && (GetFlags(flagsByToken, tokens[beforeConj].DocumentIndex) & PunctuationTokenFlags.IsFiniteVerb) != 0)
                return true;
        }

        // § 158.I.15.2 прим. г: gerund + relative pronoun "який" ("перейшовши які")
        if (endLocal > gerundLocal &&
            (GetFlags(flagsByToken, tokens[endLocal].DocumentIndex) & PunctuationTokenFlags.IsRelativeConnective) != 0)
        {
            return true;
        }

        return false;
    }

    private static bool TryExtractParticipial(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int index,
        PunctuationTokenFlags flags,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<PredicateNucleus> nuclei,
        HashSet<int> nucleusTokens,
        PackedUkTag[][] packedByToken,
        IReadOnlyList<SyntacticChunk> chunks,
        List<PhraseIsland> islands,
        out int endLocal)
    {
        endLocal = index;
        if ((flags & PunctuationTokenFlags.IsParticiple) == 0 ||
            (flags & PunctuationTokenFlags.InsideNonCommaIdiom) != 0)
        {
            return false;
        }

        // § 158.I.13 прим. 2: Predicate-bound participle/adjective after copula or in verbless clause is never detached
        if (nuclei.Count == 0 || (flags & PunctuationTokenFlags.IsNominativeNoun) != 0)
            return false;

        int prevWord = FindPreviousWordAtSameDepth(tokens, index - 1, baseDepth, delimiterContextsByToken);
        if (prevWord >= 0 &&
            (GetFlags(flagsByToken, tokens[prevWord].DocumentIndex) &
             (PunctuationTokenFlags.IsCopula | PunctuationTokenFlags.IsStrictModalPredicative)) != 0)
        {
            return false;
        }

        int headRight = FindAgreeingHeadNoun(tokens, index, searchLeft: false, baseDepth, flagsByToken, delimiterContextsByToken, packedByToken);
        if (headRight > index &&
            AreAdjacentSignificantTokens(tokens, index, headRight))
        {
            // Adjectival/participial modifier immediately preceding its head noun ("літературна мова"):
            // never misclassify as postpositive detachment on an unrelated left noun.
            return false;
        }

        int headLeft = FindAgreeingHeadNoun(tokens, index, searchLeft: true, baseDepth, flagsByToken, delimiterContextsByToken, packedByToken);
        if (headLeft >= 0)
        {
            endLocal = ExpandRightForPhrase(tokens, index, baseDepth, flagsByToken, delimiterContextsByToken, nucleusTokens, maxWords: 10);
            if (endLocal > index)
            {
                islands.Add(new PhraseIsland(
                    PhraseIslandKind.ParticipialPostpositive,
                    sentence.SentenceIndex,
                    index,
                    endLocal,
                    HeadTokenLocalIndex: headLeft,
                    RequiresLeftBoundary: true,
                    RequiresRightBoundary: HasSignificantWordAfter(tokens, endLocal),
                    IsSuppressedByException: false,
                    PravopysRef: "§ 158.I.13.1а"));
                return true;
            }
        }

        if (headRight > index)
        {
            bool modifiesPersonalPronoun = (GetFlags(flagsByToken, tokens[headRight].DocumentIndex) & PunctuationTokenFlags.IsPersonalPronoun) != 0;
            int rightLimit = FindPreviousWordAtSameDepth(tokens, headRight - 1, baseDepth, delimiterContextsByToken);
            if (rightLimit < index)
                rightLimit = index;

            if (modifiesPersonalPronoun || rightLimit > index)
            {
                endLocal = rightLimit;
                islands.Add(new PhraseIsland(
                    PhraseIslandKind.ParticipialPrepositive,
                    sentence.SentenceIndex,
                    index,
                    endLocal,
                    HeadTokenLocalIndex: headRight,
                    RequiresLeftBoundary: HasSignificantWordBefore(tokens, index),
                    RequiresRightBoundary: true,
                    IsSuppressedByException: !modifiesPersonalPronoun,
                    PravopysRef: modifiesPersonalPronoun ? "§ 158.I.13.1г" : "§ 158.I.13.1в"));
                return true;
            }
        }

        return false;
    }

    private static bool TryExtractVocative(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int index,
        PunctuationTokenFlags flags,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        PackedUkTag[][] packedByToken,
        List<PhraseIsland> islands,
        out int endLocal)
    {
        endLocal = index;
        if ((flags & PunctuationTokenFlags.InsideNonCommaIdiom) != 0)
            return false;

        bool isStrict = (flags & PunctuationTokenFlags.IsVocativeStrict) != 0;
        bool isPossible = (flags & PunctuationTokenFlags.IsVocativePossible) != 0;
        if (!isStrict && !isPossible)
            return false;

        if (!isStrict && !HasVocativeCue(tokens, index, baseDepth, flagsByToken, delimiterContextsByToken))
            return false;

        int startLocal = ExpandLeftAgreeingVocativeModifiers(tokens, index, baseDepth, delimiterContextsByToken, packedByToken);
        endLocal = index;

        islands.Add(new PhraseIsland(
            PhraseIslandKind.VocativePhrase,
            sentence.SentenceIndex,
            startLocal,
            endLocal,
            HeadTokenLocalIndex: index,
            RequiresLeftBoundary: HasSignificantWordBefore(tokens, startLocal),
            RequiresRightBoundary: HasSignificantWordAfter(tokens, endLocal),
            IsSuppressedByException: false,
            PravopysRef: "§ 158.I.8"));

        return true;
    }

    private static bool TryExtractInterjectionOrResponse(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int index,
        PunctuationTokenFlags flags,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        List<PhraseIsland> islands,
        out int endLocal)
    {
        endLocal = index;
        if ((flags & PunctuationTokenFlags.InsideNonCommaIdiom) != 0)
            return false;

        if ((flags & PunctuationTokenFlags.IsInterjection) != 0 &&
            (flags & (PunctuationTokenFlags.IsCoordinatingAdversative |
                      PunctuationTokenFlags.IsCoordinatingCopulative |
                      PunctuationTokenFlags.IsAdditiveMarker)) == 0)
        {
            // § 158.I.9 прим. 1-2: "Ой ти, дівчино," / "О болю мій," -> no comma right after О/Ой before vocative/pronoun
            int nextWord = FindNextWordAtSameDepth(tokens, index + 1, baseDepth, delimiterContextsByToken);
            bool suppressed = nextWord >= 0 &&
                (GetFlags(flagsByToken, tokens[nextWord].DocumentIndex) &
                 (PunctuationTokenFlags.IsPersonalPronoun | PunctuationTokenFlags.IsVocativeStrict | PunctuationTokenFlags.IsVocativePossible)) != 0;

            islands.Add(new PhraseIsland(
                PhraseIslandKind.Interjection,
                sentence.SentenceIndex,
                index,
                index,
                HeadTokenLocalIndex: index,
                RequiresLeftBoundary: HasSignificantWordBefore(tokens, index),
                RequiresRightBoundary: HasSignificantWordAfter(tokens, index),
                IsSuppressedByException: suppressed,
                PravopysRef: "§ 158.I.9"));
            return true;
        }

        if ((flags & PunctuationTokenFlags.IsResponseParticle) != 0 && !HasSignificantWordBefore(tokens, index))
        {
            string norm = tokens[index].NormalizedText;
            bool isStrictParticle = norm is "авжеж" or "аякже" or "еге" or "що";
            if (!isStrictParticle)
                return false;

            islands.Add(new PhraseIsland(
                PhraseIslandKind.AffirmativeNegativeParticle,
                sentence.SentenceIndex,
                index,
                index,
                HeadTokenLocalIndex: index,
                RequiresLeftBoundary: false,
                RequiresRightBoundary: HasSignificantWordAfter(tokens, index),
                IsSuppressedByException: false,
                PravopysRef: "§ 158.I.10"));
            return true;
        }

        return false;
    }

    private static bool TryExtractComparative(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int index,
        PunctuationTokenFlags flags,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        HashSet<int> nucleusTokens,
        List<PhraseIsland> islands,
        out int endLocal)
    {
        endLocal = index;
        if ((flags & PunctuationTokenFlags.IsComparativeConjunction) == 0 ||
            (flags & PunctuationTokenFlags.InsideCompoundSubordinator) != 0)
        {
            return false;
        }

        endLocal = ExpandRightForPhrase(tokens, index, baseDepth, flagsByToken, delimiterContextsByToken, nucleusTokens, maxWords: 6, stopAtFiniteVerb: false);
        if (endLocal <= index)
            return false;

        // If the comparative span contains a predicate nucleus or is a single participle/predicate modifier (§ 158.I.12 прим. 4), skip
        for (int k = index + 1; k <= endLocal; k++)
        {
            if (nucleusTokens.Contains(tokens[k].DocumentIndex) ||
                (GetFlags(flagsByToken, tokens[k].DocumentIndex) & PunctuationTokenFlags.IsParticiple) != 0)
            {
                endLocal = index;
                return false;
            }
        }

        bool suppressed = IsComparativeSuppressedByPravopys(tokens, index, endLocal, flags, baseDepth, flagsByToken, delimiterContextsByToken);

        islands.Add(new PhraseIsland(
            PhraseIslandKind.ComparativePhrase,
            sentence.SentenceIndex,
            index,
            endLocal,
            HeadTokenLocalIndex: index,
            RequiresLeftBoundary: HasSignificantWordBefore(tokens, index),
            RequiresRightBoundary: HasSignificantWordAfter(tokens, endLocal),
            IsSuppressedByException: suppressed,
            PravopysRef: "§ 158.I.12"));

        return true;
    }

    private static bool IsComparativeSuppressedByPravopys(
        IReadOnlyList<Token> tokens,
        int conjIdx,
        int endIdx,
        PunctuationTokenFlags conjFlags,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        // (а) Fixed similes / idioms (§ 158.I.12 прим. 3а)
        if ((conjFlags & PunctuationTokenFlags.InsideNonCommaIdiom) != 0)
            return true;

        // (б) Preceded by degree/negation modifier ("майже як", "зовсім як", "не як")
        int prevWord = FindPreviousWordAtSameDepth(tokens, conjIdx - 1, baseDepth, delimiterContextsByToken);
        if (prevWord >= 0)
        {
            PunctuationTokenFlags prevFlags = GetFlags(flagsByToken, tokens[prevWord].DocumentIndex);
            if ((prevFlags & PunctuationTokenFlags.IsDegreeOrNegationModifier) != 0)
                return true;

            // (е) "(не) більше/менше/раніше/довше ніж/як"
            if (tokens[prevWord].NormalizedText is "більше" or "менше" or "раніше" or "довше" or "краще" or "гірше")
                return true;

            // (в) Copular nominal predicate ("був як блискавка")
            if ((prevFlags & PunctuationTokenFlags.IsCopula) != 0)
                return true;
        }

        // (д) Role / capacity "як" ("як фахівець", "розуміли ... як послідовність"): suppress unless preceded by "такий/так/так само"
        if (tokens[conjIdx].NormalizedText == "як")
            return prevWord < 0 || tokens[prevWord].NormalizedText is not ("такий" or "така" or "таке" or "такі" or "так" or "само");

        return false;
    }

    private static bool TryExtractDetachedObjectOrClarifying(
        Sentence sentence,
        IReadOnlyList<Token> tokens,
        int index,
        PunctuationTokenFlags flags,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        HashSet<int> nucleusTokens,
        List<PhraseIsland> islands,
        out int endLocal)
    {
        endLocal = index;
        bool isDetachedObj = (flags & PunctuationTokenFlags.IsDetachedObjectPreposition) != 0;
        bool isClarifying = !isDetachedObj && (flags & PunctuationTokenFlags.IsExplanatoryMarker) != 0;

        if (!isDetachedObj && !isClarifying)
            return false;

        if (isClarifying && !HasSignificantWordBefore(tokens, index))
            return false;

        endLocal = ExpandRightForPhrase(tokens, index, baseDepth, flagsByToken, delimiterContextsByToken, nucleusTokens, maxWords: 6);
        if (endLocal <= index)
            return false;

        islands.Add(new PhraseIsland(
            isDetachedObj ? PhraseIslandKind.DetachedObject : PhraseIslandKind.ClarifyingPhrase,
            sentence.SentenceIndex,
            index,
            endLocal,
            HeadTokenLocalIndex: index,
            RequiresLeftBoundary: HasSignificantWordBefore(tokens, index),
            RequiresRightBoundary: HasSignificantWordAfter(tokens, endLocal),
            IsSuppressedByException: false,
            PravopysRef: isDetachedObj ? "§ 158.I.16" : "§ 158.I.17"));

        return true;
    }

    private static void ApplyParentheticalDetachedAdjacencyGuard(List<PhraseIsland> islands, IReadOnlyList<Token> tokens)
    {
        // § 158.I.11 прим. 3: parenthetical immediately opening a detached phrase ("Дмитро, очевидно поспішаючи, ...")
        for (int i = 0; i + 1 < islands.Count; i++)
        {
            PhraseIsland curr = islands[i];
            PhraseIsland next = islands[i + 1];

            if (curr.Kind is not (PhraseIslandKind.ParentheticalStrict or PhraseIslandKind.ParentheticalAmbiguous))
                continue;

            if (next.Kind is not (PhraseIslandKind.GerundialPhrase or PhraseIslandKind.SingleGerund or
                PhraseIslandKind.ParticipialPostpositive or PhraseIslandKind.ParticipialPrepositive or PhraseIslandKind.ClarifyingPhrase))
            {
                continue;
            }

            if (AreAdjacentSignificantTokens(tokens, curr.EndTokenLocalIndex, next.StartTokenLocalIndex))
            {
                islands[i] = curr with { RequiresRightBoundary = false };
            }
        }
    }

    private static bool AreAdjacentSignificantTokens(IReadOnlyList<Token> tokens, int endIdx, int nextStartIdx)
    {
        for (int i = endIdx + 1; i < nextStartIdx; i++)
        {
            if (!tokens[i].IsWhitespaceOrNewLine)
                return false;
        }

        return nextStartIdx > endIdx;
    }

    private static int FindAgreeingHeadNoun(
        IReadOnlyList<Token> tokens,
        int partIdx,
        bool searchLeft,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        PackedUkTag[][] packedByToken)
    {
        int docPart = tokens[partIdx].DocumentIndex;
        if ((uint)docPart >= (uint)packedByToken.Length)
            return -1;

        PackedUkTag[] partTags = packedByToken[docPart];
        int step = searchLeft ? -1 : 1;
        int checkedWords = 0;

        for (int i = partIdx + step; i >= 0 && i < tokens.Count && checkedWords < 5; i += step)
        {
            Token tok = tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;

            byte depth = GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth;
            if (depth > baseDepth)
                continue;
            if (depth < baseDepth)
                break;

            if (tok.Kind == TokenKind.Punctuation)
            {
                if (tok.Text == "," && searchLeft && checkedWords == 0)
                    continue;
                break;
            }

            if (tok.Kind != TokenKind.Word)
                continue;

            checkedWords++;
            int headDoc = tok.DocumentIndex;
            if ((uint)headDoc >= (uint)packedByToken.Length)
                continue;

            PackedUkTag[] headTags = packedByToken[headDoc];
            if (HasAdjectiveNounAgreement(partTags, headTags))
                return i;
        }

        return -1;
    }

    private static bool HasAdjectiveNounAgreement(PackedUkTag[] partTags, PackedUkTag[] headTags)
    {
        for (int p = 0; p < partTags.Length; p++)
        {
            for (int h = 0; h < headTags.Length; h++)
            {
                if (headTags[h].Pos is PartOfSpeech.Noun or PartOfSpeech.Pronoun &&
                    MorphBitmaskCodec.UnifyAdjectiveNoun(partTags[p], headTags[h]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static int ExpandLeftForGerund(
        IReadOnlyList<Token> tokens,
        int gerundIdx,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        int prevWord = FindPreviousWordAtSameDepth(tokens, gerundIdx - 1, baseDepth, delimiterContextsByToken);
        if (prevWord >= 0 &&
            AreAdjacentSignificantTokens(tokens, prevWord, gerundIdx) &&
            (GetFlags(flagsByToken, tokens[prevWord].DocumentIndex) & PunctuationTokenFlags.IsDegreeOrNegationModifier) != 0)
        {
            return prevWord;
        }

        return gerundIdx;
    }

    private static int ExpandRightForPhrase(
        IReadOnlyList<Token> tokens,
        int startIdx,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        HashSet<int> nucleusTokens,
        int maxWords,
        bool stopAtFiniteVerb = true)
    {
        int end = startIdx;
        int words = 0;

        for (int i = startIdx + 1; i < tokens.Count && words < maxWords; i++)
        {
            Token tok = tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;

            byte depth = GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth;
            if (depth > baseDepth)
                continue;
            if (depth < baseDepth || tok.Kind == TokenKind.Punctuation)
                break;

            if (tok.Kind != TokenKind.Word)
                continue;

            PunctuationTokenFlags tf = GetFlags(flagsByToken, tok.DocumentIndex);
            if ((tf & (PunctuationTokenFlags.IsSubordinatingConjunction | PunctuationTokenFlags.IsCoordinatingAdversative)) != 0)
                break;

            if (stopAtFiniteVerb && (nucleusTokens.Contains(tok.DocumentIndex) || (tf & PunctuationTokenFlags.IsFiniteVerb) != 0))
                break;

            end = i;
            words++;
        }

        return end;
    }

    private static int ExpandLeftAgreeingVocativeModifiers(
        IReadOnlyList<Token> tokens,
        int vocIdx,
        byte baseDepth,
        TokenDelimiterContext[] delimiterContextsByToken,
        PackedUkTag[][] packedByToken)
    {
        int start = vocIdx;
        int headDoc = tokens[vocIdx].DocumentIndex;
        if ((uint)headDoc >= (uint)packedByToken.Length)
            return start;

        PackedUkTag[] headTags = packedByToken[headDoc];
        for (int i = vocIdx - 1; i >= 0; i--)
        {
            Token tok = tokens[i];
            if (tok.IsWhitespaceOrNewLine)
                continue;
            if (GetDelimiterContext(delimiterContextsByToken, tok.DocumentIndex).NestingDepth != baseDepth)
                break;
            if (tok.Kind != TokenKind.Word || (uint)tok.DocumentIndex >= (uint)packedByToken.Length)
                break;

            if (HasAdjectiveNounAgreement(packedByToken[tok.DocumentIndex], headTags))
                start = i;
            else
                break;
        }

        return start;
    }

    private static bool HasVocativeCue(
        IReadOnlyList<Token> tokens,
        int vocIdx,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        int prev = FindPreviousWordAtSameDepth(tokens, vocIdx - 1, baseDepth, delimiterContextsByToken);
        return prev >= 0 && tokens[prev].NormalizedText is "о" or "ой" or "гей" or "пане" or "пані" or "шановний" or "шановна" or "дорогий" or "дорога";
    }

    private static bool IsPrecededByFusedParentheticalConjunction(
        IReadOnlyList<Token> tokens,
        int index,
        PunctuationTokenFlags[] flagsByToken)
    {
        for (int i = index - 1; i >= 0; i--)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;

            return tokens[i].Kind == TokenKind.Word &&
                   tokens[i].NormalizedText is "а" or "і" or "й" &&
                   (GetFlags(flagsByToken, tokens[index].DocumentIndex) & PunctuationTokenFlags.IsParentheticalStrict) != 0;
        }

        return false;
    }

    private static int ExtendFlagRun(
        IReadOnlyList<Token> tokens,
        int start,
        byte baseDepth,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        PunctuationTokenFlags requiredFlag)
    {
        int end = start;
        for (int i = start + 1; i < tokens.Count; i++)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;

            if (GetDelimiterContext(delimiterContextsByToken, tokens[i].DocumentIndex).NestingDepth != baseDepth)
                break;

            if (tokens[i].Kind == TokenKind.Word && (GetFlags(flagsByToken, tokens[i].DocumentIndex) & requiredFlag) != 0)
                end = i;
            else
                break;
        }

        return end;
    }

    private static HashSet<int> BuildNucleusTokenSet(IReadOnlyList<PredicateNucleus> nuclei)
    {
        var set = new HashSet<int>(nuclei.Count * 2);
        for (int i = 0; i < nuclei.Count; i++)
        {
            set.Add(nuclei[i].HeadTokenDocIndex);
            if (nuclei[i].AuxiliaryTokenDocIndex >= 0)
                set.Add(nuclei[i].AuxiliaryTokenDocIndex);
        }

        return set;
    }

    private static int FindPreviousWordAtSameDepth(
        IReadOnlyList<Token> tokens,
        int from,
        byte targetDepth,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        for (int i = from; i >= 0; i--)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;
            if (GetDelimiterContext(delimiterContextsByToken, tokens[i].DocumentIndex).NestingDepth != targetDepth)
                return -1;
            return tokens[i].Kind == TokenKind.Word ? i : -1;
        }

        return -1;
    }

    private static int FindNextWordAtSameDepth(
        IReadOnlyList<Token> tokens,
        int from,
        byte targetDepth,
        TokenDelimiterContext[] delimiterContextsByToken)
    {
        for (int i = from; i < tokens.Count; i++)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;
            if (GetDelimiterContext(delimiterContextsByToken, tokens[i].DocumentIndex).NestingDepth != targetDepth)
                return -1;
            return tokens[i].Kind == TokenKind.Word ? i : -1;
        }

        return -1;
    }

    private static bool HasSignificantWordBefore(IReadOnlyList<Token> tokens, int idx)
    {
        for (int i = idx - 1; i >= 0; i--)
        {
            if (tokens[i].Kind == TokenKind.Word)
                return true;
        }

        return false;
    }

    private static bool HasSignificantWordAfter(IReadOnlyList<Token> tokens, int idx)
    {
        for (int i = idx + 1; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == TokenKind.Word)
                return true;
        }

        return false;
    }

    private static PunctuationTokenFlags GetFlags(PunctuationTokenFlags[] flagsByToken, int docIdx) =>
        (uint)docIdx < (uint)flagsByToken.Length ? flagsByToken[docIdx] : PunctuationTokenFlags.None;

    private static TokenDelimiterContext GetDelimiterContext(TokenDelimiterContext[] contextsByToken, int docIdx) =>
        (uint)docIdx < (uint)contextsByToken.Length ? contextsByToken[docIdx] : default;
}
