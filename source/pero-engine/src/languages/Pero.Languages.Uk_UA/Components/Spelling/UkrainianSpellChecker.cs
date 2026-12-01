using System.Collections.Frozen;
using System.Text;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Engine.Analysis;
using Pero.Engine.Data.Anagrams;
using Pero.Engine.Data.Caching;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Classification;
using Pero.Engine.Spelling.Fuzzy;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Spelling.RealWord;
using Pero.Engine.Spelling.Resolvers;
using Pero.Engine.Spelling.SymSpell;
using Pero.Engine.Structure;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Spelling;

public sealed class UkrainianSpellCheckerOptions
{
    public int MinCandidatesBeforeSymSpell { get; init; } = 3;
    public int MinSplitWordLength { get; init; } = 4;
    public float DeepFuzzyTriggerEditCost { get; init; } = 0.65f;
    public bool EnableDeepFuzzyByDefault { get; init; } = true;
    public float HomoglyphDirectEditCost { get; init; } = 0.05f;
    public float HomoglyphDirectConfidence { get; init; } = 0.95f;
    public int CandidateCacheCapacityPerGeneration { get; init; } = 2_048;
}

/// <summary>
/// Unified 6-tier Ukrainian spell-checker orchestrating Tier-0 signal fingerprinting,
/// Tier-1 deterministic fast-paths (RLE + Chaining, Anagram + Kendall-Tau, Keyboard Shift, Syllable Stutter),
/// Tier-2 kinematics-weighted SymSpell + FST Subsequence Omission Solver + Ukrainian orthographic heuristics,
/// Tier-3 2D Viterbi word &amp; anchored typo-split segmentation + Two-Phase Deep Fuzzy fallback,
/// Tier-4 calibrated 9-feature Log-Linear ranking + graceful abstention gate (TYP-M11),
/// and Tier-5 Dual-Gate Real-Word contextual error detection (TYP-I01..I19).
/// </summary>
public sealed class UkrainianSpellChecker : ISpellChecker
{
    private static readonly FrozenSet<char> _allowedSingleCharUkWords =
        new HashSet<char> { 'в', 'у', 'з', 'і', 'й', 'а', 'о', 'я', 'є', 'ж', 'б' }.ToFrozenSet();

    private static readonly FrozenSet<char> _bottomRowSpaceConfusables =
        new HashSet<char> { 'с', 'м', 'и', 'т', 'ь', 'б' }.ToFrozenSet();

    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly ThreadSafeFuzzyMatcher<UkMorphologyTag> _fuzzyMatcher;
    private readonly VirtualSymSpellEngine<UkMorphologyTag> _symSpell;
    private readonly LogLinearCandidateRanker<UkMorphologyTag> _ranker;
    private readonly IReadOnlyList<ISpellingHeuristic> _heuristics;
    private readonly ArtifactsProfile _artifactsProfile;
    private readonly UkrainianSpellCheckerOptions _options;
    private readonly IUkrainianSegmentationProfile? _segmentationProfile;
    private readonly IReadOnlySet<string>? _brandExceptions;
    private readonly TypoSignalClassifier _signalClassifier;
    private readonly RunLengthElongationResolver<UkMorphologyTag> _rleResolver;
    private readonly AnagramCandidateResolver<UkMorphologyTag> _anagramResolver;
    private readonly KeyboardShiftResolver<UkMorphologyTag> _keyboardShiftResolver;
    private readonly SyllableStutterResolver<UkMorphologyTag> _syllableResolver;
    private readonly OmissionCandidateResolver<UkMorphologyTag>? _omissionResolver;
    private readonly ViterbiWordSegmenter<UkMorphologyTag> _viterbiSegmenter;
    private readonly RealWordContextualDetector<UkMorphologyTag>? _realWordDetector;
    private readonly BoundedLookupCache<SpellCandidateCacheKey, CorrectionCandidate<UkMorphologyTag>[]> _candidateCache;

    public UkrainianSpellChecker(
        CompositeLexicon<UkMorphologyTag> lexicon,
        ThreadSafeFuzzyMatcher<UkMorphologyTag> fuzzyMatcher,
        VirtualSymSpellEngine<UkMorphologyTag> symSpell,
        LogLinearCandidateRanker<UkMorphologyTag> ranker,
        IEnumerable<ISpellingHeuristic> heuristics,
        ArtifactsProfile artifactsProfile,
        UkrainianSpellCheckerOptions? options = null,
        IUkrainianSegmentationProfile? segmentationProfile = null,
        AnagramIndex? anagramIndex = null,
        TypoSignalClassifier? signalClassifier = null,
        NgramLanguageModel? ngramModel = null,
        RealWordContextualDetector<UkMorphologyTag>? realWordDetector = null,
        IMorphologicalContextScorer<UkMorphologyTag>? morphScorer = null,
        IReadOnlySet<string>? brandExceptions = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(fuzzyMatcher);
        ArgumentNullException.ThrowIfNull(symSpell);
        ArgumentNullException.ThrowIfNull(ranker);
        ArgumentNullException.ThrowIfNull(heuristics);
        ArgumentNullException.ThrowIfNull(artifactsProfile);

        _lexicon = lexicon;
        _fuzzyMatcher = fuzzyMatcher;
        _symSpell = symSpell;
        _ranker = ranker;
        _heuristics = heuristics.ToArray();
        _artifactsProfile = artifactsProfile;
        _options = options ?? new UkrainianSpellCheckerOptions();
        _segmentationProfile = segmentationProfile;
        _brandExceptions = brandExceptions;
        _signalClassifier = signalClassifier ?? new TypoSignalClassifier();
        _rleResolver = new RunLengthElongationResolver<UkMorphologyTag>(lexicon);
        _anagramResolver = new AnagramCandidateResolver<UkMorphologyTag>(
            anagramIndex ?? AnagramIndex.Empty(LanguageCode.UkUa),
            lexicon);
        _keyboardShiftResolver = new KeyboardShiftResolver<UkMorphologyTag>(lexicon, symSpell.PenaltyMatrix);
        _syllableResolver = new SyllableStutterResolver<UkMorphologyTag>(lexicon);
        _omissionResolver = lexicon.BaseFstLexicon is { } baseFst
            ? new OmissionCandidateResolver<UkMorphologyTag>(baseFst, symSpell.PenaltyMatrix)
            : null;
        _viterbiSegmenter = new ViterbiWordSegmenter<UkMorphologyTag>(
            lexicon,
            ngramModel ?? NgramLanguageModel.Empty(LanguageCode.UkUa),
            symSpell,
            _allowedSingleCharUkWords,
            _bottomRowSpaceConfusables,
            morphScorer,
            fuzzyMatcher,
            _omissionResolver);
        _realWordDetector = realWordDetector;
        _candidateCache = new BoundedLookupCache<SpellCandidateCacheKey, CorrectionCandidate<UkMorphologyTag>[]>(
            Math.Max(128, _options.CandidateCacheCapacityPerGeneration));
    }

    public IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingErrorId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingUnknownWordId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingRealWordId)
    ];

    public void ClearCache() => _candidateCache.Clear();

    public void Check(AnalyzedDocument document, IAnalysisContext context, IDiagnosticCollector collector)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(collector);

        bool checkSpellingError = collector.IsRuleEnabled(UkrainianRuleCatalog.SpellingErrorId);
        bool checkUnknownWord = collector.IsRuleEnabled(UkrainianRuleCatalog.SpellingUnknownWordId);
        bool checkRealWord = _realWordDetector is not null && collector.IsRuleEnabled(UkrainianRuleCatalog.SpellingRealWordId);

        if (!checkSpellingError && !checkUnknownWord && !checkRealWord)
            return;

        document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphLayer);
        document.Annotations.TryGetLayer<IArtifactClaimLayer>(out IArtifactClaimLayer? claimLayer);
        document.Annotations.TryGetLayer<ISentenceScopeMaskLayer>(out ISentenceScopeMaskLayer? scopeMask);

        bool[] russianProseMask = ComputeRussianProseSentenceMask(document);
        bool deepFuzzyEnabled = ResolveDeepFuzzyEnabled(context.Profile);
        var scratch = new SpellCheckerScratchpad();

        foreach (Token token in document.Tokens)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            if (token.Kind != TokenKind.Word)
                continue;

            if (scopeMask is not null && token.SentenceIndex >= 0 && !scopeMask.ShouldAnalyzeSentence(token.SentenceIndex))
                continue;

            if ((uint)token.SentenceIndex < (uint)russianProseMask.Length && russianProseMask[token.SentenceIndex])
                continue;

            if (claimLayer is not null && claimLayer.IsClaimed(token.Span))
            {
                if (context.IsInspectionMode)
                    context.RecordSpellCheckTrace(new SpellCheckTrace(token.Text, token.Span, SkippedAsClaimed: true, SkippedAsNonNative: false, []));

                continue;
            }

            if (_brandExceptions is not null && _brandExceptions.Contains(token.Text))
                continue;

            string normalizedForLookup = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
            bool isUserOrSessionIgnored = IsUserOrSessionAccepted(normalizedForLookup, token.NormalizedText, context);
            if (isUserOrSessionIgnored)
                continue;

            bool isKnownInLexicon = CheckStandardLexiconMembership(
                token,
                normalizedForLookup,
                morphLayer);

            if (isKnownInLexicon)
            {
                if (checkRealWord && !IsKnownDotAbbreviation(document, token))
                    EvaluateRealWordCandidate(document, token, normalizedForLookup, context, collector);

                continue;
            }

            if (IsKnownDotAbbreviation(document, token))
                continue;

            if (!checkSpellingError && !checkUnknownWord)
                continue;

            bool hasHomoglyphs = token.HasTrait(TokenTraits.ContainsCyrillic) &&
                                 token.HasTrait(TokenTraits.ContainsLatin) &&
                                 ContainsMappedLatinHomoglyph(token.Text);

            if (!hasHomoglyphs && UkrainianWordNormalizer.ContainsNonUkrainianChars(normalizedForLookup.AsSpan()))
            {
                if (context.IsInspectionMode)
                    context.RecordSpellCheckTrace(new SpellCheckTrace(token.Text, token.Span, SkippedAsClaimed: false, SkippedAsNonNative: true, []));

                continue;
            }

            string searchTarget = hasHomoglyphs
                ? UkrainianWordNormalizer.NormalizeForLexicon(CleanHomoglyphs(token.Text).ToLower(UkrainianLexer.UkCulture))
                : normalizedForLookup;
            char userApostropheStyle = UkrainianWordNormalizer.DetectUserApostrophe(token.Text.AsSpan());

            var cacheKey = new SpellCandidateCacheKey(searchTarget, hasHomoglyphs, deepFuzzyEnabled);
            CorrectionCandidate<UkMorphologyTag>[] singleWordCandidates = CollectOrGetCachedSingleWordCandidates(cacheKey, scratch, context);

            IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> mergedCandidates = AppendContextualSegmentations(
                document,
                token,
                searchTarget,
                singleWordCandidates,
                context.CancellationToken);

            IReadOnlyList<ScoredCandidate<UkMorphologyTag>> rankedCandidates;
            using (context.Telemetry.Measure("SpellCheck.ContextRanking"))
                rankedCandidates = _ranker.Rank(document, token, mergedCandidates, context.CancellationToken);

            if (context.IsInspectionMode)
                RecordInspectionTrace(token, rankedCandidates, context);

            // Tier 4 Graceful Abstention Gate (TYP-M11): never force garbage fixes on keyboard mash
            if (rankedCandidates.Count > 0 && _ranker.ShouldAbstain(searchTarget.AsSpan(), rankedCandidates[0]))
                rankedCandidates = [];

            var emitRequest = new DiagnosticEmitRequest(
                token,
                rankedCandidates,
                userApostropheStyle,
                checkSpellingError,
                checkUnknownWord,
                context.Profile.MaxSuggestionsPerDiagnostic);

            EmitDiagnostic(in emitRequest, collector);
        }
    }

    private bool CheckStandardLexiconMembership(
        Token token,
        string normalizedForLookup,
        IMorphologyLayer? morphLayer)
    {
        if (_lexicon.Contains(normalizedForLookup.AsSpan()))
            return true;

        return morphLayer is not null && morphLayer.IsKnownWord(token.DocumentIndex);
    }

    private bool[] ComputeRussianProseSentenceMask(AnalyzedDocument document)
    {
        IReadOnlyList<Sentence> sentences = document.Sentences;
        if (sentences.Count == 0)
            return [];

        bool[] mask = new bool[sentences.Count];
        for (int s = 0; s < sentences.Count; s++)
        {
            IReadOnlyList<Token> tokens = sentences[s].Tokens;
            int totalWords = 0;
            int ruSignals = 0;

            for (int t = 0; t < tokens.Count; t++)
            {
                Token tok = tokens[t];
                if (tok.Kind != TokenKind.Word)
                    continue;

                totalWords++;
                if (tok.HasTrait(TokenTraits.ContainsRussianOnlyCyrillic) ||
                    _artifactsProfile.RuSentenceGuardWords.Contains(tok.NormalizedText))
                {
                    ruSignals++;
                }
            }

            if ((ruSignals >= 3 && (ruSignals * 2) >= totalWords) || (ruSignals >= 2 && totalWords <= 4))
                mask[s] = true;
        }

        return mask;
    }

    private void EvaluateRealWordCandidate(
        AnalyzedDocument document,
        Token token,
        string normalizedLookupWord,
        IAnalysisContext context,
        IDiagnosticCollector collector)
    {
        if (!_realWordDetector!.TryDetect(document, token, normalizedLookupWord, out RealWordProposal<UkMorphologyTag> proposal, context.CancellationToken))
            return;

        char userApostrophe = UkrainianWordNormalizer.DetectUserApostrophe(token.Text.AsSpan());
        string restored = UkrainianWordNormalizer.RestoreApostropheStyle(proposal.WinningCandidate.Candidate.Word, userApostrophe);
        string formatted = MatchCapitalization(restored, token);

        if (string.Equals(formatted, token.Text, StringComparison.Ordinal))
            return;

        float confidence = proposal.IsSyntacticRuleHit ? 0.92f : 0.80f;
        var messageArgs = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["word"] = token.Text,
            ["suggestion"] = formatted
        };

        RuleDescriptor rule = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingRealWordId);
        SuggestedFix fix = SuggestedFix.Replace(token.Span, formatted, confidence);
        collector.Report(DiagnosticFactory.FromToken(rule, token, [fix], messageArgs, confidence, "UkrainianSpellChecker.RealWord"));
    }

    private CorrectionCandidate<UkMorphologyTag>[] CollectOrGetCachedSingleWordCandidates(
        SpellCandidateCacheKey cacheKey,
        SpellCheckerScratchpad scratch,
        IAnalysisContext context)
    {
        if (_candidateCache.TryGetValue(cacheKey, out CorrectionCandidate<UkMorphologyTag>[]? cached))
            return cached;

        scratch.Reset();
        TypoSignalProfile signal = _signalClassifier.Classify(cacheKey.SearchTarget.AsSpan(), TokenTraits.None);
        var request = new CandidateCollectionRequest(cacheKey, signal, scratch, context);

        CollectSingleWordCandidates(in request);

        CorrectionCandidate<UkMorphologyTag>[] materialized = scratch.CandidateMap.Count == 0
            ? []
            : [.. scratch.CandidateMap.Values];

        _candidateCache.Set(cacheKey, materialized);
        return materialized;
    }

    private void CollectSingleWordCandidates(in CandidateCollectionRequest request)
    {
        Dictionary<string, CorrectionCandidate<UkMorphologyTag>> candidateMap = request.Scratch.CandidateMap;

        if (request.CacheKey.HasHomoglyphs)
        {
            TryAddLexiconCandidate(
                request.CacheKey.SearchTarget,
                _options.HomoglyphDirectEditCost,
                _options.HomoglyphDirectConfidence,
                "HomoglyphClean",
                candidateMap);
        }

        // Tier 1A: Deterministic Run-Length Elongation Collapser (+ chained single-word recovery on skeletons)
        RleResolutionResult<UkMorphologyTag> rleResult = default;
        if (request.Signal.HasSignal(TypoSignalFlags.HasElongationRun3Plus))
            rleResult = CollectTierOneElongation(in request);

        // Tier 1B: O(1) Precompiled Anagram Index & Near-Anagram Recovery
        if (request.CacheKey.SearchTarget.Length >= 5)
            CollectTierOneAnagrams(in request);

        // Tier 1C: Whole-Word & Single-Hand Keyboard Shift Probe (always O(L), runs before SymSpell!)
        if (request.CacheKey.SearchTarget.Length >= 4)
            CollectTierOneKeyboardShifts(in request);

        // Tier 1D: Intra-Word Syllable Dittography, Suffix Stutter & Bigram Haplography
        if (request.CacheKey.SearchTarget.Length >= 4)
            CollectTierOneSyllableStutters(in request);

        // Tier 2A: Ukrainian Orthographic Heuristics
        CollectLinguisticHeuristics(request.CacheKey.SearchTarget, request.Scratch, request.Context, basePenalty: 0f);

        // Tier 2B: Kinematics-Weighted SymSpell 1-Edit (+ Fat-Finger Pair Pruner)
        float bestSingleEditCost = ComputeBestSingleWordEditCost(candidateMap);
        if (candidateMap.Count < _options.MinCandidatesBeforeSymSpell || bestSingleEditCost > 0.35f)
            CollectSymSpellOneEdit(in request);

        // Tier 2C: FST Subsequence Omission Solver (1..3 omitted letters + optional 1 tight phonetic/neighbor sub)
        bestSingleEditCost = ComputeBestSingleWordEditCost(candidateMap);
        if (_omissionResolver is not null &&
            !request.Signal.HasSignal(TypoSignalFlags.HasElongationRun3Plus) &&
            bestSingleEditCost > 0.35f)
        {
            CollectTierTwoOmissions(in request);
        }

        // Tier 3B: Two-Phase Root-Anchored Deep Fuzzy Automaton Fallback
        bestSingleEditCost = ComputeBestSingleWordEditCost(candidateMap);
        if (request.CacheKey.DeepFuzzyEnabled &&
            bestSingleEditCost > _options.DeepFuzzyTriggerEditCost &&
            !HasCleanContextFreeSegmentation(request.CacheKey.SearchTarget, request.Signal, rleResult))
        {
            CollectDeepFuzzyFallback(in request, rleResult);
        }
    }

    private bool HasCleanContextFreeSegmentation(
        string searchTarget,
        TypoSignalProfile signal,
        RleResolutionResult<UkMorphologyTag> rleResult)
    {
        if (signal.HasSignal(TypoSignalFlags.HasElongationRun3Plus))
        {
            string? skeleton = rleResult.ChainedSkeleton;
            if (string.IsNullOrEmpty(skeleton) || skeleton.Length < 8)
                return false;

            var rleProbe = new List<CorrectionCandidate<UkMorphologyTag>>(2);
            _viterbiSegmenter.CollectExactSegmentations(skeleton.AsSpan(), new SegmentationContext(0UL, 0UL, 3), rleProbe);
            return rleProbe.Count > 0;
        }

        if (searchTarget.Length < 9)
            return false;

        var probe = new List<CorrectionCandidate<UkMorphologyTag>>(2);
        _viterbiSegmenter.CollectExactSegmentations(searchTarget.AsSpan(), new SegmentationContext(0UL, 0UL, 3), probe);
        return probe.Count > 0;
    }

    private IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> AppendContextualSegmentations(
        AnalyzedDocument document,
        Token token,
        string searchTarget,
        CorrectionCandidate<UkMorphologyTag>[] singleWordCandidates,
        CancellationToken cancellationToken)
    {
        if (searchTarget.Length < _options.MinSplitWordLength)
            return singleWordCandidates;

        (ulong prevHash, ulong nextHash) = ResolveNeighborHashes(document, token);
        TypoSignalProfile signal = _signalClassifier.Classify(searchTarget.AsSpan(), TokenTraits.None);

        if (signal.HasSignal(TypoSignalFlags.HasElongationRun3Plus))
        {
            RleResolutionResult<UkMorphologyTag> rle = _rleResolver.Resolve(searchTarget.AsSpan());
            if (rle.DirectMatches.Count > 0 || rle.ChainedSkeleton is null || rle.ChainedSkeleton.Length < _options.MinSplitWordLength)
                return singleWordCandidates;

            var rleSplits = new List<CorrectionCandidate<UkMorphologyTag>>(2);
            _viterbiSegmenter.CollectExactSegmentations(
                rle.ChainedSkeleton.AsSpan(),
                new SegmentationContext(prevHash, nextHash, MaxSegments: 3),
                rleSplits);

            if (rleSplits.Count == 0)
                return singleWordCandidates;

            var withRleSplits = new List<CorrectionCandidate<UkMorphologyTag>>(singleWordCandidates.Length + rleSplits.Count);
            withRleSplits.AddRange(singleWordCandidates);
            for (int i = 0; i < rleSplits.Count; i++)
            {
                CorrectionCandidate<UkMorphologyTag> s = rleSplits[i];
                withRleSplits.Add(new CorrectionCandidate<UkMorphologyTag>(
                    s.Word,
                    s.EditDistance + 0.15f,
                    s.Frequency,
                    s.BaseScore + 0.15f,
                    s.Tagsets,
                    s.HeuristicConfidence,
                    s.Source));
            }

            return withRleSplits;
        }

        float bestSingleCost = ComputeBestSingleWordEditCost(singleWordCandidates);
        int maxSegments = bestSingleCost <= 0.35f ? 2 : 3;
        var segContext = new SegmentationContext(prevHash, nextHash, maxSegments);
        var splitBuffer = new List<CorrectionCandidate<UkMorphologyTag>>(4);

        _viterbiSegmenter.CollectExactSegmentations(searchTarget.AsSpan(), segContext, splitBuffer);

        // Run anchored split+typo recovery whenever no low-cost single word exists and exact splits are absent or weak
        bool shouldTryAnchoredSplit = bestSingleCost > 0.70f &&
                                      searchTarget.Length >= 7 &&
                                      (splitBuffer.Count == 0 || !HasStrongTwoPartSplit(splitBuffer));

        if (shouldTryAnchoredSplit)
            _viterbiSegmenter.CollectAnchoredTypoSplits(searchTarget.AsSpan(), splitBuffer, cancellationToken);

        if (splitBuffer.Count == 0)
            return singleWordCandidates;

        var combined = new List<CorrectionCandidate<UkMorphologyTag>>(singleWordCandidates.Length + splitBuffer.Count);
        combined.AddRange(singleWordCandidates);
        combined.AddRange(splitBuffer);
        return combined;
    }

    private static bool HasStrongTwoPartSplit(List<CorrectionCandidate<UkMorphologyTag>> splits)
    {
        for (int i = 0; i < splits.Count; i++)
        {
            if (splits[i].EditDistance <= 0.60f)
                return true;
        }

        return false;
    }

    private RleResolutionResult<UkMorphologyTag> CollectTierOneElongation(in CandidateCollectionRequest request)
    {
        using (request.Context.Telemetry.Measure("SpellCheck.Tier1.RleElongation"))
        {
            RleResolutionResult<UkMorphologyTag> rleResult = _rleResolver.Resolve(request.CacheKey.SearchTarget.AsSpan());
            for (int i = 0; i < rleResult.DirectMatches.Count; i++)
                MergeCandidate(request.Scratch.CandidateMap, rleResult.DirectMatches[i]);

            if (rleResult.PreserveDoubleSkeleton is not null)
                CollectChainedElongationSingleWordRecovery(rleResult.PreserveDoubleSkeleton, in request);

            if (rleResult.DirectMatches.Count == 0 &&
                rleResult.ChainedSkeleton is not null &&
                !string.Equals(rleResult.ChainedSkeleton, rleResult.PreserveDoubleSkeleton, StringComparison.Ordinal))
            {
                CollectChainedElongationSingleWordRecovery(rleResult.ChainedSkeleton, in request);
            }

            return rleResult;
        }
    }

    private void CollectChainedElongationSingleWordRecovery(string skeleton, in CandidateCollectionRequest request)
    {
        const float rleChainCost = 0.15f;
        Dictionary<string, CorrectionCandidate<UkMorphologyTag>> candidateMap = request.Scratch.CandidateMap;
        CancellationToken ct = request.Context.CancellationToken;

        CollectLinguisticHeuristics(skeleton, request.Scratch, request.Context, rleChainCost);

        IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> symHits = _symSpell.GetCandidates(skeleton, ct);
        for (int i = 0; i < symHits.Count; i++)
        {
            CorrectionCandidate<UkMorphologyTag> hit = symHits[i];
            MergeCandidate(candidateMap, new CorrectionCandidate<UkMorphologyTag>(
                hit.Word,
                hit.EditDistance + rleChainCost,
                hit.Frequency,
                hit.BaseScore + rleChainCost,
                hit.Tagsets,
                Math.Max(hit.HeuristicConfidence, 0.72f),
                "RleChain.SymSpell"));
        }

        if (_omissionResolver is not null)
        {
            List<CorrectionCandidate<UkMorphologyTag>> buffer = request.Scratch.ResolverBuffer;
            buffer.Clear();
            _omissionResolver.CollectCandidates(skeleton.AsSpan(), buffer, ct);

            for (int i = 0; i < buffer.Count; i++)
            {
                CorrectionCandidate<UkMorphologyTag> hit = buffer[i];
                MergeCandidate(candidateMap, new CorrectionCandidate<UkMorphologyTag>(
                    hit.Word,
                    hit.EditDistance + rleChainCost,
                    hit.Frequency,
                    hit.BaseScore + rleChainCost,
                    hit.Tagsets,
                    Math.Max(hit.HeuristicConfidence, 0.50f),
                    "RleChain.Omission"));
            }
        }
    }

    private void CollectTierOneAnagrams(in CandidateCollectionRequest request)
    {
        using (request.Context.Telemetry.Measure("SpellCheck.Tier1.AnagramIndex"))
        {
            List<CorrectionCandidate<UkMorphologyTag>> buffer = request.Scratch.ResolverBuffer;
            buffer.Clear();
            _anagramResolver.CollectCandidates(request.CacheKey.SearchTarget.AsSpan(), buffer);

            for (int i = 0; i < buffer.Count; i++)
                MergeCandidate(request.Scratch.CandidateMap, buffer[i]);
        }
    }

    private void CollectTierOneSyllableStutters(in CandidateCollectionRequest request)
    {
        List<CorrectionCandidate<UkMorphologyTag>> buffer = request.Scratch.ResolverBuffer;
        buffer.Clear();
        _syllableResolver.CollectCandidates(request.CacheKey.SearchTarget.AsSpan(), buffer);

        for (int i = 0; i < buffer.Count; i++)
            MergeCandidate(request.Scratch.CandidateMap, buffer[i]);
    }

    private void CollectTierOneKeyboardShifts(in CandidateCollectionRequest request)
    {
        List<CorrectionCandidate<UkMorphologyTag>> buffer = request.Scratch.ResolverBuffer;
        buffer.Clear();
        _keyboardShiftResolver.CollectCandidates(request.CacheKey.SearchTarget.AsSpan(), buffer);

        for (int i = 0; i < buffer.Count; i++)
            MergeCandidate(request.Scratch.CandidateMap, buffer[i]);
    }

    private void CollectTierTwoOmissions(in CandidateCollectionRequest request)
    {
        using (request.Context.Telemetry.Measure("SpellCheck.Tier2.OmissionFst"))
        {
            List<CorrectionCandidate<UkMorphologyTag>> buffer = request.Scratch.ResolverBuffer;
            buffer.Clear();
            _omissionResolver!.CollectCandidates(
                request.CacheKey.SearchTarget.AsSpan(),
                buffer,
                request.Context.CancellationToken);

            for (int i = 0; i < buffer.Count; i++)
                MergeCandidate(request.Scratch.CandidateMap, buffer[i]);
        }
    }

    private void CollectLinguisticHeuristics(
        string targetWord,
        SpellCheckerScratchpad scratch,
        IAnalysisContext context,
        float basePenalty)
    {
        using (context.Telemetry.Measure("SpellCheck.HeuristicsGeneration"))
        {
            scratch.HeuristicBuffer.Clear();
            ReadOnlySpan<char> targetSpan = targetWord.AsSpan();

            for (int h = 0; h < _heuristics.Count; h++)
                _heuristics[h].Generate(targetSpan, scratch.HeuristicBuffer);

            for (int i = 0; i < scratch.HeuristicBuffer.Count; i++)
            {
                HeuristicCandidate heuristic = scratch.HeuristicBuffer[i];
                TryAddLexiconCandidate(
                    heuristic.Word,
                    heuristic.EditCost + basePenalty,
                    heuristic.Confidence,
                    heuristic.HeuristicName,
                    scratch.CandidateMap);
            }
        }
    }

    private void CollectSymSpellOneEdit(in CandidateCollectionRequest request)
    {
        using (request.Context.Telemetry.Measure("SpellCheck.SymSpell"))
        {
            foreach (CorrectionCandidate<UkMorphologyTag> symCandidate in _symSpell.GetCandidates(
                         request.CacheKey.SearchTarget,
                         request.Context.CancellationToken))
            {
                MergeCandidate(request.Scratch.CandidateMap, symCandidate);
            }

            if (ComputeBestSingleWordEditCost(request.Scratch.CandidateMap) > _options.DeepFuzzyTriggerEditCost)
            {
                foreach (CorrectionCandidate<UkMorphologyTag> prunedCandidate in _symSpell.GetFatFingerPrunedCandidates(
                             request.CacheKey.SearchTarget,
                             request.Context.CancellationToken))
                {
                    MergeCandidate(request.Scratch.CandidateMap, prunedCandidate);
                }
            }
        }
    }

    private void CollectDeepFuzzyFallback(
        in CandidateCollectionRequest request,
        RleResolutionResult<UkMorphologyTag> rleResult)
    {
        using (request.Context.Telemetry.Measure("SpellCheck.FuzzyMatcher"))
        {
            bool useRleSkeleton = request.Signal.HasSignal(TypoSignalFlags.HasElongationRun3Plus) &&
                                  rleResult.ChainedSkeleton is { Length: >= 3 };

            string fuzzyTarget = useRleSkeleton
                ? rleResult.ChainedSkeleton!
                : request.CacheKey.SearchTarget;

            float chainPenalty = useRleSkeleton ? 0.15f : 0f;

            foreach (CorrectionCandidate<UkMorphologyTag> fuzzyCandidate in _fuzzyMatcher.Suggest(
                         fuzzyTarget,
                         request.Context.CancellationToken))
            {
                if (chainPenalty > 0f)
                {
                    MergeCandidate(request.Scratch.CandidateMap, new CorrectionCandidate<UkMorphologyTag>(
                        fuzzyCandidate.Word,
                        fuzzyCandidate.EditDistance + chainPenalty,
                        fuzzyCandidate.Frequency,
                        fuzzyCandidate.BaseScore + chainPenalty,
                        fuzzyCandidate.Tagsets,
                        fuzzyCandidate.HeuristicConfidence,
                        "RleChain.Fuzzy"));
                }
                else
                {
                    MergeCandidate(request.Scratch.CandidateMap, fuzzyCandidate);
                }
            }
        }
    }

    private static bool IsAllBadTags(IReadOnlyList<UkMorphologyTag> tags)
    {
        if (tags.Count == 0)
            return false;

        for (int i = 0; i < tags.Count; i++)
        {
            if ((tags[i].Features & GrammarFeatures.Bad) == 0)
                return false;
        }

        return true;
    }

    private static (ulong PrevHash, ulong NextHash) ResolveNeighborHashes(AnalyzedDocument document, Token token)
    {
        Sentence? sentence = (uint)token.SentenceIndex < (uint)document.Sentences.Count
            ? document.Sentences[token.SentenceIndex]
            : null;

        Token? prev = sentence is not null
            ? sentence.GetPreviousSignificantToken(token)
            : document.GetPreviousSignificantToken(token);
        Token? next = sentence is not null
            ? sentence.GetNextSignificantToken(token)
            : document.GetNextSignificantToken(token);

        ulong prevHash = prev is { Kind: TokenKind.Word }
            ? MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(prev.NormalizedText))
            : 0UL;
        ulong nextHash = next is { Kind: TokenKind.Word }
            ? MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(next.NormalizedText))
            : 0UL;
        return (prevHash, nextHash);
    }

    private static bool IsUserOrSessionAccepted(string normalizedForLookup, string rawNormalized, IAnalysisContext context)
    {
        if (context.Profile.SessionIgnoredWords is { Count: > 0 } ignored &&
            (ignored.Contains(rawNormalized) || ignored.Contains(normalizedForLookup)))
        {
            return true;
        }

        return context.UserLexicon is not null &&
               (context.UserLexicon.Contains(rawNormalized.AsSpan()) ||
                context.UserLexicon.Contains(normalizedForLookup.AsSpan()));
    }

    private static float ComputeBestSingleWordEditCost(
        Dictionary<string, CorrectionCandidate<UkMorphologyTag>> candidateMap)
    {
        float best = float.PositiveInfinity;
        foreach (CorrectionCandidate<UkMorphologyTag> candidate in candidateMap.Values)
        {
            if (string.Equals(candidate.Source, "SymSpell.Split", StringComparison.Ordinal))
                continue;

            if (candidate.EditDistance < best)
                best = candidate.EditDistance;
        }

        return best;
    }

    private static float ComputeBestSingleWordEditCost(CorrectionCandidate<UkMorphologyTag>[] candidates)
    {
        float best = float.PositiveInfinity;
        for (int i = 0; i < candidates.Length; i++)
        {
            if (string.Equals(candidates[i].Source, "SymSpell.Split", StringComparison.Ordinal))
                continue;

            if (candidates[i].EditDistance < best)
                best = candidates[i].EditDistance;
        }

        return best;
    }

    private static void RecordInspectionTrace(
        Token token,
        IReadOnlyList<ScoredCandidate<UkMorphologyTag>> rankedCandidates,
        IAnalysisContext context)
    {
        var traces = new ScoredCandidateTrace[rankedCandidates.Count];
        for (int i = 0; i < rankedCandidates.Count; i++)
            traces[i] = rankedCandidates[i].Breakdown.ToTrace(rankedCandidates[i].Candidate.Word);

        context.RecordSpellCheckTrace(new SpellCheckTrace(
            token.Text,
            token.Span,
            SkippedAsClaimed: false,
            SkippedAsNonNative: false,
            traces));
    }

    private static void EmitDiagnostic(in DiagnosticEmitRequest request, IDiagnosticCollector collector)
    {
        var messageArgs = new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = request.Token.Text };

        if (request.RankedCandidates.Count > 0)
        {
            if (!request.CheckSpellingError)
                return;

            var fixes = new List<SuggestedFix>(Math.Min(request.RankedCandidates.Count, request.MaxSuggestions));
            var seenSuggestions = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < request.RankedCandidates.Count && fixes.Count < request.MaxSuggestions; i++)
            {
                ScoredCandidate<UkMorphologyTag> scored = request.RankedCandidates[i];
                string restored = UkrainianWordNormalizer.RestoreApostropheStyle(
                    scored.Candidate.Word,
                    request.UserApostropheStyle);
                string formatted = MatchCapitalization(restored, request.Token);

                if (!seenSuggestions.Add(formatted))
                    continue;

                float confidence = Math.Clamp(1.0f / (1.0f + Math.Max(0f, scored.Breakdown.TotalEnergy)), 0.10f, 1.0f);
                SuggestedFix fix = string.Equals(scored.Candidate.Source, "SymSpell.Split", StringComparison.Ordinal)
                    ? SuggestedFix.Split(request.Token.Span, formatted, confidence)
                    : SuggestedFix.Replace(request.Token.Span, formatted, confidence);

                fixes.Add(fix);
            }

            if (fixes.Count > 0)
            {
                RuleDescriptor rule = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingErrorId);
                collector.Report(DiagnosticFactory.FromToken(rule, request.Token, fixes, messageArgs, fixes[0].Confidence, "UkrainianSpellChecker"));
                return;
            }
        }

        if (!request.CheckUnknownWord)
            return;

        RuleDescriptor unknownRule = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingUnknownWordId);
        collector.Report(DiagnosticFactory.FromToken(unknownRule, request.Token, [], messageArgs, 0.85f, "UkrainianSpellChecker"));
    }

    private bool IsKnownDotAbbreviation(AnalyzedDocument document, Token token)
    {
        if (_segmentationProfile is null)
            return false;

        Token? next = document.GetNextToken(token);
        if (next is not { Kind: TokenKind.Punctuation, Text: "." } ||
            !next.HasTrait(TokenTraits.AdjacentToPrevious))
        {
            return false;
        }

        string lower = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
        if (_segmentationProfile.StructuralAbbreviations.Contains(lower) ||
            _segmentationProfile.TitleAbbreviations.Contains(lower) ||
            _segmentationProfile.UnitAbbreviations.Contains(lower))
        {
            return true;
        }

        Token? prevSig = document.GetPreviousSignificantToken(token);
        if (prevSig is { Kind: TokenKind.Punctuation, Text: "." })
        {
            Token? prevWord = document.GetPreviousSignificantToken(prevSig);
            if (prevWord is { Kind: TokenKind.Word })
            {
                string composite = $"{prevWord.NormalizedText}.{lower}";
                if (_segmentationProfile.StructuralAbbreviations.Contains(composite) ||
                    _segmentationProfile.UnitAbbreviations.Contains(composite))
                {
                    return true;
                }
            }
        }
        else if (prevSig is { Kind: TokenKind.Punctuation, Text: "-" })
        {
            Token? prevDot = document.GetPreviousSignificantToken(prevSig);
            if (prevDot is { Kind: TokenKind.Punctuation, Text: "." })
            {
                Token? prevWord = document.GetPreviousSignificantToken(prevDot);
                if (prevWord is { Kind: TokenKind.Word } &&
                    _segmentationProfile.StructuralAbbreviations.Contains($"{prevWord.NormalizedText}.-{lower}"))
                {
                    return true;
                }
            }
        }

        Token? nextSigAfterDot = document.GetNextSignificantToken(next);
        if (nextSigAfterDot is { Kind: TokenKind.Word })
        {
            Token? secondDot = document.GetNextToken(nextSigAfterDot);
            if (secondDot is { Kind: TokenKind.Punctuation, Text: "." } &&
                secondDot.HasTrait(TokenTraits.AdjacentToPrevious))
            {
                string forwardComposite = $"{lower}.{nextSigAfterDot.NormalizedText}";
                if (_segmentationProfile.StructuralAbbreviations.Contains(forwardComposite) ||
                    _segmentationProfile.UnitAbbreviations.Contains(forwardComposite))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void TryAddLexiconCandidate(
        string word,
        float editCost,
        float heuristicConfidence,
        string source,
        Dictionary<string, CorrectionCandidate<UkMorphologyTag>> candidateMap)
    {
        if (!_lexicon.TryGetFrequencyAndTags(word.AsSpan(), out byte frequency, out UkMorphologyTag[] tags))
            return;

        if (IsAllBadTags(tags))
            return;

        float baseScore = editCost - (frequency * 0.025f) - (heuristicConfidence * 0.40f);
        var candidate = new CorrectionCandidate<UkMorphologyTag>(
            word,
            editCost,
            frequency,
            baseScore,
            tags,
            heuristicConfidence,
            source);

        MergeCandidate(candidateMap, candidate);
    }

    private static void MergeCandidate(
        Dictionary<string, CorrectionCandidate<UkMorphologyTag>> map,
        CorrectionCandidate<UkMorphologyTag> candidate)
    {
        if (!map.TryGetValue(candidate.Word, out CorrectionCandidate<UkMorphologyTag> existing) ||
            candidate.BaseScore < existing.BaseScore)
        {
            map[candidate.Word] = candidate;
        }
    }

    private bool ResolveDeepFuzzyEnabled(AnalysisProfile profile)
    {
        string? flag = profile.GetLanguageOption("enableDeepFuzzy");
        return flag is not null && bool.TryParse(flag, out bool parsed)
            ? parsed
            : _options.EnableDeepFuzzyByDefault;
    }

    private bool ContainsMappedLatinHomoglyph(string word)
    {
        foreach (char c in word)
        {
            if (_artifactsProfile.HomoglyphMap.ContainsKey(c))
                return true;
        }

        return false;
    }

    private string CleanHomoglyphs(string word)
    {
        var sb = new StringBuilder(word.Length);
        foreach (char c in word)
            sb.Append(_artifactsProfile.HomoglyphMap.TryGetValue(c, out char cyr) ? cyr : c);

        return sb.ToString();
    }

    private static string MatchCapitalization(string suggestion, Token originalToken)
    {
        string original = originalToken.Text;
        if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(suggestion))
            return suggestion;

        if (originalToken.HasTrait(TokenTraits.InvertedCase))
            return char.ToUpper(suggestion[0], UkrainianLexer.UkCulture) + suggestion[1..];

        bool hasLetter = false;
        bool allUpper = true;
        foreach (char c in original)
        {
            if (!char.IsLetter(c))
                continue;

            hasLetter = true;
            if (!char.IsUpper(c))
            {
                allUpper = false;
                break;
            }
        }

        if (hasLetter && allUpper)
            return suggestion.ToUpper(UkrainianLexer.UkCulture);

        if (char.IsUpper(original[0]))
            return char.ToUpper(suggestion[0], UkrainianLexer.UkCulture) + suggestion[1..];

        return suggestion;
    }

    private sealed class SpellCheckerScratchpad
    {
        public Dictionary<string, CorrectionCandidate<UkMorphologyTag>> CandidateMap { get; } = new(StringComparer.Ordinal);
        public List<HeuristicCandidate> HeuristicBuffer { get; } = new(8);
        public List<CorrectionCandidate<UkMorphologyTag>> ResolverBuffer { get; } = new(8);

        public void Reset()
        {
            CandidateMap.Clear();
            HeuristicBuffer.Clear();
            ResolverBuffer.Clear();
        }
    }

    private readonly record struct SpellCandidateCacheKey(
        string SearchTarget,
        bool HasHomoglyphs,
        bool DeepFuzzyEnabled);

    private readonly struct CandidateCollectionRequest(
        SpellCandidateCacheKey cacheKey,
        TypoSignalProfile signal,
        SpellCheckerScratchpad scratch,
        IAnalysisContext context)
    {
        public SpellCandidateCacheKey CacheKey { get; } = cacheKey;
        public TypoSignalProfile Signal { get; } = signal;
        public SpellCheckerScratchpad Scratch { get; } = scratch;
        public IAnalysisContext Context { get; } = context;
    }

    private readonly struct DiagnosticEmitRequest(
        Token token,
        IReadOnlyList<ScoredCandidate<UkMorphologyTag>> rankedCandidates,
        char userApostropheStyle,
        bool checkSpellingError,
        bool checkUnknownWord,
        int maxSuggestions)
    {
        public Token Token { get; } = token;
        public IReadOnlyList<ScoredCandidate<UkMorphologyTag>> RankedCandidates { get; } = rankedCandidates;
        public char UserApostropheStyle { get; } = userApostropheStyle;
        public bool CheckSpellingError { get; } = checkSpellingError;
        public bool CheckUnknownWord { get; } = checkUnknownWord;
        public int MaxSuggestions { get; } = maxSuggestions;
    }
}
