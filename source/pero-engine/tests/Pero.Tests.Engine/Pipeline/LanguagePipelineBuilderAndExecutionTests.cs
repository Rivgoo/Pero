using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Lexing;
using Pero.Engine.Observability;
using Pero.Engine.Pipeline;
using Pero.Engine.Pipeline.Stages;
using Pero.Engine.PreTokenization;
using Pero.Engine.Structure;
using Pero.Engine.Structure.Rules;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Engine.Pipeline;

public sealed class LanguagePipelineBuilderAndExecutionTests
{
    private static readonly RuleId _preRule = new("PRE_RULE");
    private static readonly RuleId _spellRule = new("SPELL_RULE");
    private static readonly RuleId _postRule = new("POST_RULE");

    [Fact]
    public void Build_MissingRequiredComponents_ReturnsPipelineValidationError()
    {
        new LanguagePipelineBuilder().Build()
            .AssertFailure(ErrorType.Validation, "Pipeline.InvalidConfiguration");

        new LanguagePipelineBuilder()
            .UsePreTokenizer(new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault()))
            .Build()
            .AssertFailure(ErrorType.Validation, "Pipeline.InvalidConfiguration");

        new LanguagePipelineBuilder()
            .UsePreTokenizer(new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault()))
            .UseLexer(new FiniteStateLexer())
            .Build()
            .AssertFailure(ErrorType.Validation, "Pipeline.InvalidConfiguration");
    }

    [Fact]
    public void AddAnalyzer_InvalidComponentNotImplementingScopeInterface_ThrowsArgumentException()
    {
        var invalidComponent = new InvalidScopeAnalyzer();
        Action act = () => new LanguagePipelineBuilder().AddAnalyzer(invalidComponent);
        act.Should().ThrowExactly<ArgumentException>().WithParameterName("component");
    }

    [Fact]
    public void Execute_RunsAllStagesInDeterministicOrder_PublishesClaims_AndSkipsDisabledComponents()
    {
        var stageLog = new List<string>();
        var preAnalyzer = new RecordingSentenceAnalyzer("Pre", AnalyzerPhase.PreSpelling, _preRule, claimFirstWord: true);
        var postAnalyzer = new RecordingParagraphAnalyzer("Post", AnalyzerPhase.PostSpelling, _postRule);
        var docAnalyzer = new RecordingDocumentAnalyzer("Doc", AnalyzerPhase.PostSpelling, _postRule);
        var spellChecker = new RecordingSpellChecker(_spellRule);

        var structureOptions = new StructuralBreakOptions(
            new HashSet<string>(StringComparer.Ordinal) { ".", "!" },
            new HashSet<string>(StringComparer.Ordinal) { ")" });

        CompiledPipeline pipeline = new LanguagePipelineBuilder()
            .UsePreTokenizer(new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault()))
            .UseLexer(new FiniteStateLexer())
            .UseCompoundResolver(new LexiconCompoundResolver(), _ => false)
            .UseStructureBuilder(new HierarchicalDocumentBuilder(structureOptions, [new PunctuationBoundaryRule()]))
            .AddPreMorphologyStage(new RecordingPipelineStage("CustomPreMorph", stageLog))
            .UseMorphologyEnricher(new StubMorphologyEnricher(stageLog))
            .AddPostMorphologyStage(new RecordingPipelineStage("CustomPostMorph", stageLog))
            .AddAnalyzers([preAnalyzer, postAnalyzer, docAnalyzer])
            .UseSpellChecker(spellChecker)
            .Build()
            .AssertSuccess();

        pipeline.Stages.Select(static s => s.Name).Should().Equal(
            "Normalization",
            "PreTokenization",
            "Lexing",
            "CompoundResolution",
            "DocumentStructure",
            "CustomPreMorph",
            "Morphology",
            "CustomPostMorph",
            "PreSpellingAnalysis",
            "SpellCheck",
            "PostSpellingAnalysis",
            "Arbitration");

        var catalog = new Dictionary<RuleId, RuleDescriptor>
        {
            [_preRule] = new(_preRule, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 90),
            [_spellRule] = new(_spellRule, DiagnosticCategory.Spelling, DiagnosticSeverity.Error, AnalysisScope.Document, 45),
            [_postRule] = new(_postRule, DiagnosticCategory.Typography, DiagnosticSeverity.Info, AnalysisScope.Paragraph, 25)
        };

        var activeContext = new AnalysisExecutionContext(
            new SourceText("Привіт світ."),
            AnalysisProfile.Default,
            userLexicon: null,
            catalog,
            new TelemetryCollector(),
            NullPeroLogger.Instance,
            isInspectionMode: false,
            CancellationToken.None);

        pipeline.Execute(activeContext);

        stageLog.Should().Equal("CustomPreMorph", "MorphologyEnrich", "CustomPostMorph");
        preAnalyzer.InvocationCount.Should().Be(1);
        postAnalyzer.InvocationCount.Should().Be(1);
        docAnalyzer.InvocationCount.Should().Be(1);
        spellChecker.InvocationCount.Should().Be(1);
        spellChecker.ObservedClaimedSpanCount.Should().Be(1);

        // Disabled SpellRule and PostRule must completely skip SpellChecker and PostSpelling analyzers
        var disabledProfile = new AnalysisProfile(disabledRules: new HashSet<RuleId> { _spellRule, _postRule });
        var filteredContext = new AnalysisExecutionContext(
            new SourceText("Привіт світ."),
            disabledProfile,
            userLexicon: null,
            catalog,
            NullTelemetryCollector.Instance,
            NullPeroLogger.Instance,
            isInspectionMode: false,
            CancellationToken.None);

        pipeline.Execute(filteredContext);

        preAnalyzer.InvocationCount.Should().Be(2);
        postAnalyzer.InvocationCount.Should().Be(1);
        docAnalyzer.InvocationCount.Should().Be(1);
        spellChecker.InvocationCount.Should().Be(1);
    }

    private sealed class InvalidScopeAnalyzer : IAnalysisComponent
    {
        public string Name => "Invalid";
        public AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;
        public IReadOnlyCollection<RuleDescriptor> SupportedRules => [];
    }

    private sealed class StubMorphologyEnricher(List<string> log) : IMorphologyEnricher
    {
        public void Enrich(AnalyzedDocument document, IUserLexicon? userLexicon = null, CancellationToken cancellationToken = default) =>
            log.Add("MorphologyEnrich");
    }

    private sealed class RecordingSentenceAnalyzer(string name, AnalyzerPhase phase, RuleId ruleId, bool claimFirstWord) : ISentenceAnalyzer
    {
        public int InvocationCount { get; private set; }
        public string Name => name;
        public AnalyzerPhase Phase => phase;
        public IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
            [new RuleDescriptor(ruleId, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 90)];

        public void Analyze(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
        {
            InvocationCount++;
            if (claimFirstWord && sentence.Tokens.Count > 0)
                collector.ClaimSpan(sentence.Tokens[0].Span);
        }
    }

    private sealed class RecordingParagraphAnalyzer(string name, AnalyzerPhase phase, RuleId ruleId) : IParagraphAnalyzer
    {
        public int InvocationCount { get; private set; }
        public string Name => name;
        public AnalyzerPhase Phase => phase;
        public IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
            [new RuleDescriptor(ruleId, DiagnosticCategory.Typography, DiagnosticSeverity.Info, AnalysisScope.Paragraph, 25)];

        public void Analyze(Paragraph paragraph, IAnalysisContext context, IDiagnosticCollector collector) =>
            InvocationCount++;
    }

    private sealed class RecordingDocumentAnalyzer(string name, AnalyzerPhase phase, RuleId ruleId) : IDocumentAnalyzer
    {
        public int InvocationCount { get; private set; }
        public string Name => name;
        public AnalyzerPhase Phase => phase;
        public IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
            [new RuleDescriptor(ruleId, DiagnosticCategory.Typography, DiagnosticSeverity.Info, AnalysisScope.Document, 25)];

        public void Analyze(AnalyzedDocument document, IAnalysisContext context, IDiagnosticCollector collector) =>
            InvocationCount++;
    }

    private sealed class RecordingSpellChecker(RuleId ruleId) : ISpellChecker
    {
        public int InvocationCount { get; private set; }
        public int ObservedClaimedSpanCount { get; private set; }

        public IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
            [new RuleDescriptor(ruleId, DiagnosticCategory.Spelling, DiagnosticSeverity.Error, AnalysisScope.Document, 45)];

        public void Check(AnalyzedDocument document, IAnalysisContext context, IDiagnosticCollector collector)
        {
            InvocationCount++;
            if (document.Annotations.TryGetLayer<IArtifactClaimLayer>(out IArtifactClaimLayer? claims))
                ObservedClaimedSpanCount = claims.ClaimedSpans.Count;
        }
    }
}
