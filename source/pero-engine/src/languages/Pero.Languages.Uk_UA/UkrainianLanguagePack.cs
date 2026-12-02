using System.Buffers;
using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Diagnostics;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Core.Resources;
using Pero.Engine.Arbitration;
using Pero.Engine.Data.Anagrams;
using Pero.Engine.Data.Fst;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Lexing;
using Pero.Engine.Normalization;
using Pero.Engine.Pipeline;
using Pero.Engine.PreTokenization;
using Pero.Engine.Resources;
using Pero.Engine.Runtime;
using Pero.Engine.Spelling.Classification;
using Pero.Engine.Spelling.Fuzzy;
using Pero.Engine.Spelling.Penalty;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Spelling.RealWord;
using Pero.Engine.Spelling.SymSpell;
using Pero.Engine.Structure;
using Pero.Engine.Structure.Rules;
using Pero.Languages.Uk_UA.Components;
using Pero.Languages.Uk_UA.Components.Disambiguation;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Components.Punctuation;
using Pero.Languages.Uk_UA.Components.Segmentation.Rules;
using Pero.Languages.Uk_UA.Components.Spelling;
using Pero.Languages.Uk_UA.Components.Spelling.Context;
using Pero.Languages.Uk_UA.Components.Spelling.Heuristics;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Dictionaries.Fuzzy;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Rules.Artifacts;
using Pero.Languages.Uk_UA.Rules.Grammar;
using Pero.Languages.Uk_UA.Rules.Punctuation;
using Pero.Languages.Uk_UA.Rules.Spacing;
using Pero.Languages.Uk_UA.Rules.Structural;
using Pero.Languages.Uk_UA.Rules.Typography;

namespace Pero.Languages.Uk_UA;

/// <summary>
/// Self-contained Ukrainian (<c>uk-UA</c>) Bounded Context assembling all externalized JSON profiles,
/// compiled FST lexicon, N-gram model, optional Anagram signature index, shallow phrase chunker,
/// bidirectional AC-3 disambiguator, UPAS Stage A MWE tagger &amp; Stage B clause/delimiter topology parser,
/// inflectional repair engine, 6-tier kinematics-weighted spell-checker, Tier-5 real-word detector,
/// and 9 analyzers into a thread-safe <see cref="ILanguageRuntime"/>.
/// </summary>
public sealed class UkrainianLanguagePack : ILanguagePack
{
    public const string EmbeddedResourcePrefix = "Pero.Languages.Uk_UA.Resources";

    private const string DictionaryAsset = "uk_UA.perodic";
    private const string NgramAsset = "uk_UA.perongram";
    private const string AnagramAsset = "uk_UA.peroanagram";
    private const string SegmentationAsset = "segmentation.json";
    private const string ReduplicationsAsset = "reduplications.json";
    private const string ArtifactsAsset = "artifacts.json";
    private const string RealWordRulesAsset = "real_word_rules.json";
    private const string NumbersUnitsAsset = "numbers_units.json";
    private const string CapitalizationExceptionsAsset = "capitalization_exceptions.json";
    private const string MorphologyAgreementAsset = "morphology_agreement.json";
    private const string PenaltyMatrixAsset = "penalty_matrix.json";
    private const string PunctuationRulesAsset = "punctuation_rules.json";
    private const string SpellingScoringAsset = "spelling_scoring.json";

    private static readonly FrozenSet<char> _ukLeftEdgeNoiseChars =
        new HashSet<char> { 'я', 'ф', 'с', 'м' }.ToFrozenSet();

    private static readonly FrozenSet<char> _ukRightEdgeNoiseChars =
        new HashSet<char> { 'ю', 'є', 'ж', 'ї', 'с', 'м' }.ToFrozenSet();

    private static readonly TypoSignalClassifierProfile _ukSignalProfile = new()
    {
        ForeignScriptChars = SearchValues.Create("ыэъё"),
        LeftEdgeNoiseChars = SearchValues.Create("яфсм"),
        RightEdgeNoiseChars = SearchValues.Create("юєжїсм"),
        ApostropheClusterLeadChars = SearchValues.Create("бпвмфрдзс"),
        ApostropheClusterFollowChars = SearchValues.Create("яюєї"),
        RuleOfNineLeadChars = SearchValues.Create("дтзсцчшжр"),
        RuleOfNineFollowChars = SearchValues.Create("іи")
    };

    public LanguageCode Code => LanguageCode.UkUa;
    public string NativeName => "Українська";

    public LanguageCapabilities Capabilities =>
        LanguageCapabilities.SpellCheck |
        LanguageCapabilities.GrammarAndStyle |
        LanguageCapabilities.Morphology |
        LanguageCapabilities.ParadigmGeneration |
        LanguageCapabilities.NgramContextRanking |
        LanguageCapabilities.UserLexicon;

    public static IResourceProvider CreateEmbeddedResourceProvider() =>
        new AssemblyResourceProvider(typeof(UkrainianLanguagePack).Assembly, EmbeddedResourcePrefix);

    public async Task<Result<ILanguageRuntime>> BuildRuntimeAsync(
        IResourceProvider resourceProvider,
        IPeroLogger logger,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resourceProvider);
        ArgumentNullException.ThrowIfNull(logger);

        cancellationToken.ThrowIfCancellationRequested();

        var warnings = new List<EngineWarning>();

        Result<LoadedAssets> assetsResult = await LoadAllAssetsAsync(
            resourceProvider,
            logger,
            warnings,
            cancellationToken).ConfigureAwait(false);

        if (assetsResult.IsFailure)
            return assetsResult.ToFailure<ILanguageRuntime>();

        LoadedAssets assets = assetsResult.Value;

        var compositeLexicon = new CompositeLexicon<UkMorphologyTag>(assets.BaseLexicon);

        var disambiguationRules = new IDisambiguationRule[]
        {
            new PrepositionCaseDisambiguationRule(assets.MorphologyAgreement),
            new AdjectiveNounAgreementDisambiguationRule()
        };

        var shallowChunker = new UkrainianShallowChunker(assets.MorphologyAgreement, assets.Segmentation);
        var ac3Disambiguator = new Ac3MorphologicalDisambiguator(assets.MorphologyAgreement, compositeLexicon);
        var mweSignalTagger = new UkrainianMweSignalTagger(assets.Punctuation, assets.MorphologyAgreement);
        var clauseAndPhraseParser = new UkrainianClauseAndPhraseParser(assets.Punctuation, assets.MorphologyAgreement);
        var repairEngine = new InflectionalRepairEngine(compositeLexicon, assets.NgramModel, assets.MorphologyAgreement);

        var fuzzyOptions = new FuzzySearchOptions(
            maxResults: assets.SpellingScoring.FuzzyMaxResults,
            maxInitialDistance: assets.SpellingScoring.FuzzyMaxInitialDistance,
            maxNodesVisited: assets.SpellingScoring.FuzzyMaxNodesVisited,
            transpositionCost: assets.SpellingScoring.SameHandTranspositionCost,
            crossHandTranspositionCost: assets.SpellingScoring.CrossHandTranspositionCost,
            fatFingerCost: assets.SpellingScoring.FatFingerDeletionCost);

        var fuzzyMatcher = new ThreadSafeFuzzyMatcher<UkMorphologyTag>(
            assets.BaseLexicon,
            assets.PenaltyMatrix,
            fuzzyOptions);

        var symSpellOptions = new SymSpellOptions(
            transpositionCost: assets.SpellingScoring.SameHandTranspositionCost,
            crossHandTranspositionCost: assets.SpellingScoring.CrossHandTranspositionCost,
            fatFingerDeletionCost: assets.SpellingScoring.FatFingerDeletionCost,
            collinearGlideDeletionCost: assets.SpellingScoring.CollinearGlideDeletionCost,
            edgeNoiseDeletionCost: assets.SpellingScoring.EdgeNoiseDeletionCost,
            leftEdgeNoiseChars: _ukLeftEdgeNoiseChars,
            rightEdgeNoiseChars: _ukRightEdgeNoiseChars);

        var symSpell = new VirtualSymSpellEngine<UkMorphologyTag>(
            compositeLexicon,
            assets.PenaltyMatrix,
            symSpellOptions);

        var morphScorer = new UkMorphologicalContextScorer(assets.MorphologyAgreement);
        var ranker = new LogLinearCandidateRanker<UkMorphologyTag>(
            assets.NgramModel,
            assets.SpellingWeights,
            morphScorer,
            compositeLexicon,
            assets.PenaltyMatrix);

        ISpellingHeuristic[] heuristics =
        [
            new CrossOsDiacriticHeuristic(
                assets.SpellingScoring.CrossOsDiacriticEditCost,
                assets.SpellingScoring.CrossOsDiacriticConfidence),
            new ApostropheHeuristic(
                assets.SpellingScoring.ApostropheHeuristicEditCost,
                assets.SpellingScoring.ApostropheHeuristicConfidence),
            new SoftSignAndGeminationHeuristic(
                assets.SpellingScoring.SoftSignAndGeminationEditCost,
                assets.SpellingScoring.SoftSignAndGeminationConfidence),
            new ConsonantSimplificationHeuristic(
                assets.SpellingScoring.ConsonantSimplificationEditCost,
                assets.SpellingScoring.ConsonantSimplificationConfidence),
            new SurzhykSuffixHeuristic(
                assets.SpellingScoring.SurzhykSuffixEditCost,
                assets.SpellingScoring.SurzhykSuffixConfidence),
            new RuleOfNineHeuristic(
                assets.SpellingScoring.RuleOfNineEditCost,
                assets.SpellingScoring.RuleOfNineConfidence),
            new PrefixHeuristic(
                assets.SpellingScoring.PrefixHeuristicEditCost,
                assets.SpellingScoring.PrefixHeuristicConfidence),
            new VerbEndingHeuristic(
                assets.SpellingScoring.VerbEndingEditCost,
                assets.SpellingScoring.VerbEndingConfidence)
        ];

        var spellCheckerOptions = new UkrainianSpellCheckerOptions
        {
            MinCandidatesBeforeSymSpell = assets.SpellingScoring.MinCandidatesBeforeSymSpell,
            MinSplitWordLength = assets.SpellingScoring.MinSplitWordLength,
            DeepFuzzyTriggerEditCost = assets.SpellingScoring.DeepFuzzyTriggerEditCost,
            EnableDeepFuzzyByDefault = assets.SpellingScoring.EnableDeepFuzzyByDefault,
            HomoglyphDirectEditCost = assets.SpellingScoring.HomoglyphDirectEditCost,
            HomoglyphDirectConfidence = assets.SpellingScoring.HomoglyphDirectConfidence
        };

        var realWordSyntacticRule = new UkRealWordSyntacticRule(
            assets.RealWordRules,
            assets.Artifacts,
            assets.MorphologyAgreement);

        var realWordDetector = new RealWordContextualDetector<UkMorphologyTag>(
            compositeLexicon,
            assets.NgramModel,
            symSpell,
            ranker,
            realWordSyntacticRule,
            morphScorer,
            assets.RealWordRules.DetectionOptions);

        var spellChecker = new UkrainianSpellChecker(
            compositeLexicon,
            fuzzyMatcher,
            symSpell,
            ranker,
            heuristics,
            assets.Artifacts,
            spellCheckerOptions,
            assets.Segmentation,
            assets.AnagramIndex,
            new TypoSignalClassifier(_ukSignalProfile),
            assets.NgramModel,
            realWordDetector,
            morphScorer,
            assets.BrandExceptions);

        var structureOptions = new StructuralBreakOptions(
            assets.Segmentation.Terminators,
            assets.Segmentation.ClosingQuotes);

        ISentenceBoundaryRule[] boundaryRules =
        [
            new PunctuationBoundaryRule(),
            new DirectSpeechBoundaryRule(assets.Segmentation),
            new ExclamationQuestionBoundaryRule(),
            new EllipsisBoundaryRule(),
            new AbbreviationBoundaryRule(assets.Segmentation)
        ];

        var structureBuilder = new HierarchicalDocumentBuilder(structureOptions, boundaryRules);

        var punctuationContextScorer = new UkPunctuationContextScorer(assets.NgramModel);

        IAnalysisComponent[] analyzers =
        [
            new EncodingAndMarkupArtifactAnalyzer(compositeLexicon, assets.Artifacts),
            new OcrAndLayoutArtifactAnalyzer(compositeLexicon, assets.Artifacts, symSpell, assets.NgramModel),
            new WordBoundaryAndSpacingAnalyzer(
                compositeLexicon,
                assets.BrandExceptions,
                assets.NgramModel,
                symSpell,
                assets.RealWordRules,
                assets.Artifacts),
            new MorphosyntacticAgreementAnalyzer(
                assets.MorphologyAgreement,
                repairEngine,
                assets.NgramModel,
                assets.Segmentation,
                assets.Artifacts),
            new StructuralIntegrityAnalyzer(),
            new DuplicationAnalyzer(assets.Reduplications),
            new NumberAndUnitAnalyzer(compositeLexicon, assets.NumbersUnits, assets.Segmentation),
            new CaseAndCapitalizationAnalyzer(assets.BrandExceptions),
            new PunctuationAnalyzer(compositeLexicon, assets.Segmentation, assets.NgramModel),
            new ClauseAndConjunctionPunctuationAnalyzer(),
            new DetachedConstituentPunctuationAnalyzer(),
            new ParentheticalVocativeAndInterjectionAnalyzer(punctuationContextScorer),
            new PredicateDashAndColonPunctuationAnalyzer(),
            new DirectSpeechQuoteAndBracketPunctuationAnalyzer(),
            new TerminalAbbreviationAndRubricationAnalyzer()
        ];

        var morphologyEnricher = new UkrainianMorphologyEnricher(
            compositeLexicon,
            disambiguationRules,
            assets.MorphologyAgreement,
            shallowChunker,
            ac3Disambiguator,
            mweSignalTagger,
            clauseAndPhraseParser);

        Result<CompiledPipeline> pipelineResult = new LanguagePipelineBuilder()
            .UseNormalizer(new StandardTextNormalizer())
            .UsePreTokenizer(new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault()))
            .UseLexer(new UkrainianLexer())
            .UseCompoundResolver(
                new LexiconCompoundResolver(),
                candidate => IsKnownCompoundCandidate(candidate, assets.BaseLexicon, assets.Segmentation))
            .UseStructureBuilder(structureBuilder)
            .UseMorphologyEnricher(morphologyEnricher)
            .UseSpellChecker(spellChecker)
            .AddAnalyzers(analyzers)
            .UseArbiter(new DiagnosticArbiter())
            .Build();

        if (pipelineResult.IsFailure)
            return pipelineResult.ToFailure<ILanguageRuntime>();

        LanguageCapabilities capabilities = Capabilities;
        if (assets.NgramModel.IsEmpty)
            capabilities &= ~LanguageCapabilities.NgramContextRanking;

        var metadata = new LanguageMetadata(
            Code,
            NativeName,
            capabilities,
            assets.BaseLexicon.Metadata,
            assets.NgramModel.Metadata.BigramCount,
            assets.NgramModel.Metadata.TrigramCount,
            UkrainianRuleCatalog.AllRules);

        var runtimeOptions = new LanguageRuntimeOptions<UkMorphologyTag>(
            metadata,
            UkrainianRuleCatalog.RulesById,
            pipelineResult.Value,
            compositeLexicon,
            warnings,
            static word => UkrainianWordNormalizer.NormalizeLookupQuery(word),
            () =>
            {
                fuzzyMatcher.ClearCache();
                spellChecker.ClearCache();
            });

        return Result<ILanguageRuntime>.Ok(new LanguageRuntime<UkMorphologyTag>(runtimeOptions));
    }

    private static bool IsKnownCompoundCandidate(
        ReadOnlySpan<char> candidate,
        FstMorphologicalLexicon<UkMorphologyTag> baseLexicon,
        UkrainianSegmentationProfile segmentation)
    {
        if (baseLexicon.Contains(candidate))
            return true;

        if (UkrainianWordNormalizer.NeedsNormalization(candidate))
        {
            Span<char> normalizedBuffer = candidate.Length <= 128
                ? stackalloc char[candidate.Length]
                : new char[candidate.Length];

            int written = UkrainianWordNormalizer.NormalizeForLexicon(candidate, normalizedBuffer);
            ReadOnlySpan<char> normalized = normalizedBuffer[..written];

            if (baseLexicon.Contains(normalized))
                return true;

            return ContainsInCompoundTokens(normalized, segmentation);
        }

        return ContainsInCompoundTokens(candidate, segmentation);
    }

    private static bool ContainsInCompoundTokens(
        ReadOnlySpan<char> candidate,
        UkrainianSegmentationProfile segmentation)
    {
        if (segmentation.CompoundTokens is FrozenSet<string> frozenCompounds &&
            frozenCompounds.TryGetAlternateLookup<ReadOnlySpan<char>>(out FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> lookup))
        {
            return lookup.Contains(candidate);
        }

        return segmentation.CompoundTokens.Contains(candidate.ToString());
    }

    private async Task<Result<LoadedAssets>> LoadAllAssetsAsync(
        IResourceProvider provider,
        IPeroLogger logger,
        List<EngineWarning> warnings,
        CancellationToken cancellationToken)
    {
        Result<FstMorphologicalLexicon<UkMorphologyTag>> lexiconResult =
            await LoadLexiconAsync(provider, cancellationToken).ConfigureAwait(false);
        if (lexiconResult.IsFailure)
            return lexiconResult.ToFailure<LoadedAssets>();

        NgramLanguageModel ngramModel = await LoadNgramWithFallbackAsync(
            Code,
            provider,
            logger,
            warnings,
            cancellationToken).ConfigureAwait(false);

        AnagramIndex anagramIndex = await LoadAnagramWithFallbackAsync(
            Code,
            provider,
            logger,
            warnings,
            cancellationToken).ConfigureAwait(false);

        Result<SegmentationAssetDto> segDto = await LoadJsonAssetAsync(
            provider, SegmentationAsset, UkAssetsJsonContext.Default.SegmentationAssetDto, cancellationToken).ConfigureAwait(false);
        if (segDto.IsFailure)
            return segDto.ToFailure<LoadedAssets>();

        Result<ReduplicationsAssetDto> redDto = await LoadJsonAssetAsync(
            provider, ReduplicationsAsset, UkAssetsJsonContext.Default.ReduplicationsAssetDto, cancellationToken).ConfigureAwait(false);
        if (redDto.IsFailure)
            return redDto.ToFailure<LoadedAssets>();

        Result<ArtifactsAssetDto> artDto = await LoadJsonAssetAsync(
            provider, ArtifactsAsset, UkAssetsJsonContext.Default.ArtifactsAssetDto, cancellationToken).ConfigureAwait(false);
        if (artDto.IsFailure)
            return artDto.ToFailure<LoadedAssets>();

        Result<ArtifactsProfile> artifactsResult = ArtifactsProfile.FromDto(artDto.Value);
        if (artifactsResult.IsFailure)
            return artifactsResult.ToFailure<LoadedAssets>();

        Result<RealWordRulesAssetDto> rwDto = await LoadJsonAssetAsync(
            provider, RealWordRulesAsset, UkAssetsJsonContext.Default.RealWordRulesAssetDto, cancellationToken).ConfigureAwait(false);
        if (rwDto.IsFailure)
            return rwDto.ToFailure<LoadedAssets>();

        Result<RealWordRulesProfile> realWordResult = RealWordRulesProfile.FromDto(rwDto.Value);
        if (realWordResult.IsFailure)
            return realWordResult.ToFailure<LoadedAssets>();

        Result<NumbersUnitsAssetDto> numDto = await LoadJsonAssetAsync(
            provider, NumbersUnitsAsset, UkAssetsJsonContext.Default.NumbersUnitsAssetDto, cancellationToken).ConfigureAwait(false);
        if (numDto.IsFailure)
            return numDto.ToFailure<LoadedAssets>();

        Result<NumbersUnitsProfile> numProfileResult = NumbersUnitsProfile.FromDto(numDto.Value);
        if (numProfileResult.IsFailure)
            return numProfileResult.ToFailure<LoadedAssets>();

        Result<CapitalizationExceptionsAssetDto> capDto = await LoadJsonAssetAsync(
            provider, CapitalizationExceptionsAsset, UkAssetsJsonContext.Default.CapitalizationExceptionsAssetDto, cancellationToken).ConfigureAwait(false);
        if (capDto.IsFailure)
            return capDto.ToFailure<LoadedAssets>();

        Result<MorphologyAgreementAssetDto> morphDto = await LoadJsonAssetAsync(
            provider, MorphologyAgreementAsset, UkAssetsJsonContext.Default.MorphologyAgreementAssetDto, cancellationToken).ConfigureAwait(false);
        if (morphDto.IsFailure)
            return morphDto.ToFailure<LoadedAssets>();

        Result<MorphologyAgreementProfile> morphProfileResult = MorphologyAgreementProfile.FromDto(morphDto.Value);
        if (morphProfileResult.IsFailure)
            return morphProfileResult.ToFailure<LoadedAssets>();

        Result<PenaltyMatrixAssetDto> penaltyDto = await LoadJsonAssetAsync(
            provider, PenaltyMatrixAsset, UkAssetsJsonContext.Default.PenaltyMatrixAssetDto, cancellationToken).ConfigureAwait(false);
        if (penaltyDto.IsFailure)
            return penaltyDto.ToFailure<LoadedAssets>();

        Result<SafePenaltyMatrix> penaltyResult = UkrainianPenaltyMatrixFactory.CreateFromDto(penaltyDto.Value);
        if (penaltyResult.IsFailure)
            return penaltyResult.ToFailure<LoadedAssets>();

        Result<PunctuationAssetDto> punctDto = await LoadJsonAssetAsync(
            provider, PunctuationRulesAsset, UkAssetsJsonContext.Default.PunctuationAssetDto, cancellationToken).ConfigureAwait(false);
        if (punctDto.IsFailure)
            return punctDto.ToFailure<LoadedAssets>();

        Result<PunctuationProfile> punctProfileResult = PunctuationProfile.FromDto(punctDto.Value);
        if (punctProfileResult.IsFailure)
            return punctProfileResult.ToFailure<LoadedAssets>();

        Result<SpellingScoringAssetDto> scoringDto = await LoadJsonAssetAsync(
            provider, SpellingScoringAsset, UkAssetsJsonContext.Default.SpellingScoringAssetDto, cancellationToken).ConfigureAwait(false);
        if (scoringDto.IsFailure)
            return scoringDto.ToFailure<LoadedAssets>();

        SpellingScoringWeights weights = scoringDto.Value.ToWeights();
        Result weightsValidation = weights.Validate();
        if (weightsValidation.IsFailure)
            return weightsValidation.ToFailure<LoadedAssets>();

        return Result<LoadedAssets>.Ok(new LoadedAssets(
            lexiconResult.Value,
            ngramModel,
            anagramIndex,
            UkrainianSegmentationProfile.FromDto(segDto.Value),
            redDto.Value.ValidReduplications.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            artifactsResult.Value,
            realWordResult.Value,
            numProfileResult.Value,
            capDto.Value.BrandAndTechnicalExceptions.ToFrozenSet(StringComparer.Ordinal),
            morphProfileResult.Value,
            penaltyResult.Value,
            punctProfileResult.Value,
            scoringDto.Value,
            weights));
    }

    private async Task<Result<FstMorphologicalLexicon<UkMorphologyTag>>> LoadLexiconAsync(
        IResourceProvider provider,
        CancellationToken cancellationToken)
    {
        await using Stream? stream = await OpenAssetStreamAsync(provider, DictionaryAsset, cancellationToken).ConfigureAwait(false);
        if (stream is null)
            return EngineErrors.MissingResource(DictionaryAsset);

        var decoder = new UkMorphologyDecoder();
        return await FstMorphologicalLexicon.LoadAsync(stream, decoder, Code, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<NgramLanguageModel> LoadNgramWithFallbackAsync(
        LanguageCode language,
        IResourceProvider provider,
        IPeroLogger logger,
        List<EngineWarning> warnings,
        CancellationToken cancellationToken)
    {
        try
        {
            await using Stream? stream = await OpenAssetStreamAsync(provider, NgramAsset, cancellationToken).ConfigureAwait(false);
            if (stream is null)
            {
                const string missingCode = "UK_NGRAM_MISSING";
                string msg = $"Optional N-gram resource '{NgramAsset}' was not found; falling back to unigram ranking.";
                logger.Log(PeroLogLevel.Warning, nameof(UkrainianLanguagePack), missingCode, msg);
                warnings.Add(new EngineWarning(missingCode, msg, nameof(UkrainianLanguagePack)));
                return NgramLanguageModel.Empty(language);
            }

            Result<NgramLanguageModel> loadResult = await NgramLanguageModel.LoadAsync(
                stream,
                language,
                cancellationToken).ConfigureAwait(false);

            if (loadResult.IsSuccess)
                return loadResult.Value;

            const string loadFailedCode = "UK_NGRAM_LOAD_FAILED";
            string failureMsg = $"N-gram model '{NgramAsset}' failed to load ({loadResult.Error.Code}: {loadResult.Error.Description}); falling back to unigram ranking.";
            logger.Log(PeroLogLevel.Warning, nameof(UkrainianLanguagePack), loadFailedCode, failureMsg);
            warnings.Add(new EngineWarning(loadFailedCode, failureMsg, nameof(UkrainianLanguagePack)));
            return NgramLanguageModel.Empty(language);
        }
        catch (IOException ex)
        {
            const string ioCode = "UK_NGRAM_IO_ERROR";
            string msg = $"I/O failure reading '{NgramAsset}': {ex.Message}; falling back to unigram ranking.";
            logger.Log(PeroLogLevel.Warning, nameof(UkrainianLanguagePack), ioCode, msg, ex);
            warnings.Add(new EngineWarning(ioCode, msg, nameof(UkrainianLanguagePack)));
            return NgramLanguageModel.Empty(language);
        }
    }

    private static async Task<AnagramIndex> LoadAnagramWithFallbackAsync(
        LanguageCode language,
        IResourceProvider provider,
        IPeroLogger logger,
        List<EngineWarning> warnings,
        CancellationToken cancellationToken)
    {
        try
        {
            await using Stream? stream = await OpenAssetStreamAsync(provider, AnagramAsset, cancellationToken).ConfigureAwait(false);
            if (stream is null)
            {
                const string missingCode = "UK_ANAGRAM_MISSING";
                string msg = $"Optional anagram index '{AnagramAsset}' was not found; multi-character permutation fast-path disabled.";
                logger.Log(PeroLogLevel.Warning, nameof(UkrainianLanguagePack), missingCode, msg);
                warnings.Add(new EngineWarning(missingCode, msg, nameof(UkrainianLanguagePack)));
                return AnagramIndex.Empty(language);
            }

            Result<AnagramIndex> loadResult = await AnagramIndex.LoadAsync(
                stream,
                language,
                cancellationToken).ConfigureAwait(false);

            if (loadResult.IsSuccess)
                return loadResult.Value;

            const string loadFailedCode = "UK_ANAGRAM_LOAD_FAILED";
            string failureMsg = $"Anagram index '{AnagramAsset}' failed to load ({loadResult.Error.Code}: {loadResult.Error.Description}); permutation fast-path disabled.";
            logger.Log(PeroLogLevel.Warning, nameof(UkrainianLanguagePack), loadFailedCode, failureMsg);
            warnings.Add(new EngineWarning(loadFailedCode, failureMsg, nameof(UkrainianLanguagePack)));
            return AnagramIndex.Empty(language);
        }
        catch (IOException ex)
        {
            const string ioCode = "UK_ANAGRAM_IO_ERROR";
            string msg = $"I/O failure reading '{AnagramAsset}': {ex.Message}; permutation fast-path disabled.";
            logger.Log(PeroLogLevel.Warning, nameof(UkrainianLanguagePack), ioCode, msg, ex);
            warnings.Add(new EngineWarning(ioCode, msg, nameof(UkrainianLanguagePack)));
            return AnagramIndex.Empty(language);
        }
    }

    private static async Task<Result<T>> LoadJsonAssetAsync<T>(
        IResourceProvider provider,
        string assetFileName,
        JsonTypeInfo<T> jsonTypeInfo,
        CancellationToken cancellationToken)
    {
        try
        {
            await using Stream? stream = await OpenAssetStreamAsync(provider, assetFileName, cancellationToken).ConfigureAwait(false);
            if (stream is null)
                return EngineErrors.MissingResource(assetFileName);

            T? parsed = await JsonSerializer.DeserializeAsync(stream, jsonTypeInfo, cancellationToken).ConfigureAwait(false);
            if (parsed is null)
                return EngineErrors.InvalidAssetSchema(assetFileName, "Deserialized JSON payload was null.");

            return Result<T>.Ok(parsed);
        }
        catch (JsonException ex)
        {
            return EngineErrors.InvalidAssetSchema(assetFileName, ex.Message);
        }
        catch (IOException ex)
        {
            return EngineErrors.ResourceReadFailed(assetFileName, ex.Message);
        }
    }

    private static ValueTask<Stream?> OpenAssetStreamAsync(
        IResourceProvider provider,
        string assetFileName,
        CancellationToken cancellationToken) =>
        provider.OpenReadAsync(assetFileName, cancellationToken);

    private sealed record LoadedAssets(
        FstMorphologicalLexicon<UkMorphologyTag> BaseLexicon,
        NgramLanguageModel NgramModel,
        AnagramIndex AnagramIndex,
        UkrainianSegmentationProfile Segmentation,
        FrozenSet<string> Reduplications,
        ArtifactsProfile Artifacts,
        RealWordRulesProfile RealWordRules,
        NumbersUnitsProfile NumbersUnits,
        FrozenSet<string> BrandExceptions,
        MorphologyAgreementProfile MorphologyAgreement,
        SafePenaltyMatrix PenaltyMatrix,
        PunctuationProfile Punctuation,
        SpellingScoringAssetDto SpellingScoring,
        SpellingScoringWeights SpellingWeights);
}
