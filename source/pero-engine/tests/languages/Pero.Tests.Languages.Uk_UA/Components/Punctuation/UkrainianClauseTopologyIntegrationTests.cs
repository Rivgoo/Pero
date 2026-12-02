using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Data.Fst;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Lexing;
using Pero.Engine.Normalization;
using Pero.Engine.PreTokenization;
using Pero.Engine.Structure;
using Pero.Engine.Structure.Rules;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Components;
using Pero.Languages.Uk_UA.Components.Disambiguation;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Components.Punctuation;
using Pero.Languages.Uk_UA.Components.Segmentation.Rules;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Components.Punctuation;

[Collection(UkrainianEngineCollection.Name)]
public sealed class UkrainianClauseTopologyIntegrationTests(UkrainianEngineFixture fixture)
{
    [Fact]
    public void FullEngine_WithTelemetryEnabled_RecordsMweTaggingAndClauseTopologyStagesAndPreservesIncrementalParity()
    {
        const string sampleText =
            "Поезія — це завжди неповторність. Він зайшов і сів, тому що на вулиці холодно.";

        AnalysisReport fullReport = fixture.Engine.Analyze(
            new AnalysisCommand(sampleText, LanguageCode.UkUa, collectTelemetry: true)).AssertSuccess();

        fullReport.Telemetry.Should().NotBeNull();
        fullReport.Telemetry!.TimingsMs.Should().ContainKey("Morphology.MweSignalTagging");
        fullReport.Telemetry.TimingsMs.Should().ContainKey("Morphology.ClauseTopology");
        fullReport.Diagnostics.Should().BeEmpty();

        IncrementalAnalysisReport incReport = fixture.Engine.AnalyzeIncremental(
            new IncrementalAnalysisCommand(
                "upas-pass12-parity",
                baseVersion: 0,
                targetVersion: 1,
                mode: IncrementalSyncMode.Full,
                language: LanguageCode.UkUa,
                fullText: sampleText,
                timeBudgetMs: 10_000.0)).AssertSuccess();

        incReport.IsComplete.Should().BeTrue();
        incReport.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task MorphologyEnricher_WithRealCompiledUkrainianDictionary_PublishesPopulatedUkClauseTopologyLayer()
    {
        var provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();

        FstMorphologicalLexicon<UkMorphologyTag> baseLexicon;
        await using (Stream dictStream = (await provider.OpenReadAsync("uk_UA.perodic"))!)
        {
            baseLexicon = FstMorphologicalLexicon.Load(dictStream, new UkMorphologyDecoder(), LanguageCode.UkUa).AssertSuccess();
        }

        await using Stream segStream = (await provider.OpenReadAsync("segmentation.json"))!;
        SegmentationAssetDto segDto = System.Text.Json.JsonSerializer.Deserialize(
            segStream,
            UkAssetsJsonContext.Default.SegmentationAssetDto)!;
        UkrainianSegmentationProfile segProfile = UkrainianSegmentationProfile.FromDto(segDto);

        await using Stream morphStream = (await provider.OpenReadAsync("morphology_agreement.json"))!;
        MorphologyAgreementAssetDto morphDto = System.Text.Json.JsonSerializer.Deserialize(
            morphStream,
            UkAssetsJsonContext.Default.MorphologyAgreementAssetDto)!;
        MorphologyAgreementProfile morphProfile = MorphologyAgreementProfile.FromDto(morphDto).AssertSuccess();

        await using Stream punctStream = (await provider.OpenReadAsync("punctuation_rules.json"))!;
        PunctuationAssetDto punctDto = System.Text.Json.JsonSerializer.Deserialize(
            punctStream,
            UkAssetsJsonContext.Default.PunctuationAssetDto)!;
        PunctuationProfile punctProfile = PunctuationProfile.FromDto(punctDto).AssertSuccess();

        var composite = new CompositeLexicon<UkMorphologyTag>(baseLexicon);
        var enricher = new UkrainianMorphologyEnricher(
            composite,
            [new PrepositionCaseDisambiguationRule(morphProfile), new AdjectiveNounAgreementDisambiguationRule()],
            morphProfile,
            new UkrainianShallowChunker(morphProfile, segProfile),
            new Ac3MorphologicalDisambiguator(morphProfile, composite),
            new UkrainianMweSignalTagger(punctProfile, morphProfile),
            new UkrainianClauseAndPhraseParser(punctProfile, morphProfile));

        const string text =
            "Шевченко писав: «Борітеся — поборете». Він, на жаль, прийшов і сів, тому що на вулиці було холодно. " +
            "Поезія — це завжди неповторність.";

        var normalizer = new StandardTextNormalizer();
        NormalizedTextResult norm = normalizer.Normalize(new SourceText(text));
        var preTokenizer = new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault());
        IReadOnlyList<TextFragment> fragments = preTokenizer.Scan(norm.NormalizedText);
        var lexer = new UkrainianLexer();
        IReadOnlyList<Token> rawTokens = lexer.Tokenize(fragments);
        var compoundResolver = new LexiconCompoundResolver();
        IReadOnlyList<Token> tokens = compoundResolver.Resolve(
            norm.NormalizedText,
            rawTokens,
            span => baseLexicon.Contains(span) || segProfile.CompoundTokens.Contains(span.ToString()));

        var structureBuilder = new HierarchicalDocumentBuilder(
            new StructuralBreakOptions(segProfile.Terminators, segProfile.ClosingQuotes),
            [
                new PunctuationBoundaryRule(),
                new DirectSpeechBoundaryRule(segProfile),
                new ExclamationQuestionBoundaryRule(),
                new EllipsisBoundaryRule(),
                new AbbreviationBoundaryRule(segProfile)
            ]);

        AnalyzedDocument document = structureBuilder.Build(
            new SourceText(text),
            norm.NormalizedText,
            norm.SourceMap,
            tokens,
            fragments);

        enricher.Enrich(document);

        IUkClauseTopologyLayer topology = document.Annotations.GetRequiredLayer<IUkClauseTopologyLayer>();

        // Sentence 0: "Шевченко писав: «Борітеся — поборете»."
        IReadOnlyList<DelimiterPairSpan> s0Delims = topology.GetSentenceDelimiterTree(0);
        s0Delims.Should().ContainSingle().Which.Kind.Should().Be(DelimiterKind.OuterQuote);

        IReadOnlyList<PredicateNucleus> s0Nuclei = topology.GetSentencePredicateNuclei(0);
        s0Nuclei.Should().HaveCountGreaterThanOrEqualTo(2);
        s0Nuclei[0].Kind.Should().Be(PredicateNucleusKind.FiniteVerb);

        // Sentence 1: "Він, на жаль, прийшов і сів, тому що на вулиці було холодно."
        IReadOnlyList<MweMatch> s1Mwes = topology.GetSentenceMweMatches(1);
        s1Mwes.Should().Contain(m => m.Kind == MweKind.MultiWordParenthetical && m.CanonicalPatternId == "на жаль");
        s1Mwes.Should().Contain(m => m.Kind == MweKind.CompoundSubordinator && m.CanonicalPatternId == "тому що");

        IReadOnlyList<PredicateNucleus> s1Nuclei = topology.GetSentencePredicateNuclei(1);
        s1Nuclei.Should().HaveCount(3);
        s1Nuclei[0].Kind.Should().Be(PredicateNucleusKind.FiniteVerb);
        s1Nuclei[1].Kind.Should().Be(PredicateNucleusKind.FiniteVerb);
        s1Nuclei[1].SharesSubjectWithPrevious.Should().BeTrue();
        s1Nuclei[2].Kind.Should().Be(PredicateNucleusKind.PredicativeAdverb);

        // Sentence 2: "Поезія — це завжди неповторність."
        IReadOnlyList<PredicateNucleus> s2Nuclei = topology.GetSentencePredicateNuclei(2);
        s2Nuclei.Should().ContainSingle().Which.Kind.Should().Be(PredicateNucleusKind.ZeroCopulaNominal);
    }
}
