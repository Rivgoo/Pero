using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Lexicon;
using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Engine;
using Pero.Engine.Data.Lexicon;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Engine.Runtime;

public sealed class PeroEngineLifecycleAndConcurrencyTests
{
    private static readonly RuleId _highRule = new("STUB_HIGH");
    private static readonly RuleId _lowRule = new("STUB_LOW");
    private static readonly RuleId _traceRule = new("STUB_TRACE");

    [Fact]
    public async Task Lifecycle_RegistrationInitializationFailureRetryAndCatalog_WorkAsContracted()
    {
        var logger = new RecordingPeroLogger();
        using var engine = new PeroEngine(logger);
        var provider = new InMemoryResourceProvider();

        // Unregistered language checks
        engine.Analyze(new AnalysisCommand("test", LanguageCode.EnUs)).AssertFailure(ErrorType.NotFound, "Language.NotSupported");
        engine.Inspect(new InspectionCommand("test", LanguageCode.EnUs)).AssertFailure(ErrorType.NotFound, "Language.NotSupported");
        engine.LookupWord(LanguageCode.EnUs, "word").AssertFailure(ErrorType.NotFound, "Language.NotSupported");
        engine.GenerateParadigm(LanguageCode.EnUs, "word").AssertFailure(ErrorType.NotFound, "Language.NotSupported");
        engine.ConfigureUserLexicon(LanguageCode.EnUs, new InMemoryUserLexicon()).AssertFailure(ErrorType.NotFound, "Language.NotSupported");
        (await engine.InitializeLanguageAsync(LanguageCode.EnUs, provider)).AssertFailure(ErrorType.NotFound, "Language.NotSupported");

        int attempts = 0;
        var pack = new StubLanguagePack(LanguageCode.EnUs, "English")
        {
            Warnings = [new EngineWarning("STUB_WARN", "Optional model degraded", "StubPack")],
            CustomRuntimeBuilder = async (resProvider, log, ct) =>
            {
                await Task.Yield();
                if (Interlocked.Increment(ref attempts) == 1)
                    return EngineErrors.MissingResource("transient.bin");

                var fallbackPack = new StubLanguagePack(LanguageCode.EnUs, "English")
                {
                    Warnings = [new EngineWarning("STUB_WARN", "Optional model degraded", "StubPack")]
                };
                return await fallbackPack.BuildRuntimeAsync(resProvider, log, ct);
            }
        };

        engine.RegisterLanguagePack(pack).AssertSuccess();
        engine.RegisterLanguagePack(pack).AssertFailure(ErrorType.Conflict, "Language.DuplicatePack");
        engine.IsLanguageInitialized(LanguageCode.EnUs).Should().BeFalse();

        engine.Analyze(new AnalysisCommand("test", LanguageCode.EnUs))
            .AssertFailure(ErrorType.NotInitialized, "Language.NotInitialized");

        // Attempt 1 fails cleanly without poisoning retry
        (await engine.InitializeLanguageAsync(LanguageCode.EnUs, provider))
            .AssertFailure(ErrorType.ResourceUnavailable, "Resource.Missing");

        // Attempt 2 succeeds and logs warnings
        LanguageInitializationReport initReport = (await engine.InitializeLanguageAsync(LanguageCode.EnUs, provider)).AssertSuccess();
        initReport.Metadata.Code.Should().Be(LanguageCode.EnUs);
        initReport.Warnings.Should().ContainSingle().Which.Code.Should().Be("STUB_WARN");
        engine.IsLanguageInitialized(LanguageCode.EnUs).Should().BeTrue();
        logger.HasEvent("STUB_WARN").Should().BeTrue();
        logger.HasEvent("Language.Initialized").Should().BeTrue();

        EngineCatalog catalog = engine.GetCatalog();
        catalog.RegisteredLanguages.Should().ContainSingle().Which.Should().Be(LanguageCode.EnUs);
        catalog.InitializedLanguages.Should().ContainSingle().Which.NativeName.Should().Be("English");
    }

    [Fact]
    public async Task InitializeLanguageAsync_SixteenConcurrentCalls_BuildRuntimeStrictlyOnce()
    {
        using var engine = new PeroEngine();
        var pack = new StubLanguagePack(LanguageCode.UkUa, "Українська");
        pack.BaseLexicon.Add("тест", "тест", new SyntheticMorphologyTag("noun"), 20);
        engine.RegisterLanguagePack(pack).AssertSuccess();

        var provider = new InMemoryResourceProvider();
        Task<Result<LanguageInitializationReport>>[] tasks = Enumerable.Range(0, 16)
            .Select(_ => engine.InitializeLanguageAsync(LanguageCode.UkUa, provider))
            .ToArray();

        Result<LanguageInitializationReport>[] results = await Task.WhenAll(tasks);

        results.Should().AllSatisfy(static r => r.AssertSuccess());
        pack.BuildInvocationCount.Should().Be(1);
    }

    [Fact]
    public async Task AnalyzeInspectLookupParadigmAndUserLexicon_ExecuteAllSixUseCasesCleanly()
    {
        using var engine = new PeroEngine();
        var pack = new StubLanguagePack(LanguageCode.UkUa, "Українська")
        {
            Rules =
            [
                new RuleDescriptor(_highRule, DiagnosticCategory.Artifact, DiagnosticSeverity.Error, AnalysisScope.Sentence, 90),
                new RuleDescriptor(_traceRule, DiagnosticCategory.Spelling, DiagnosticSeverity.Warning, AnalysisScope.Document, 40),
                new RuleDescriptor(_lowRule, DiagnosticCategory.Style, DiagnosticSeverity.Info, AnalysisScope.Sentence, 20)
            ],
            ConfigurePipeline = builder =>
            {
                builder.UseMorphologyEnricher(new StubMorphEnricher());
                builder.AddAnalyzer(new CollidingOverlapAnalyzer());
                builder.UseSpellChecker(new StubTracingSpellChecker());
            }
        };

        pack.BaseLexicon
            .Add("книга", "книга", new SyntheticMorphologyTag("noun", "v_naz"), 25)
            .Add("книги", "книга", new SyntheticMorphologyTag("noun", "v_rod"), 20);

        engine.RegisterLanguagePack(pack).AssertSuccess();
        (await engine.InitializeLanguageAsync(LanguageCode.UkUa, new InMemoryResourceProvider())).AssertSuccess();

        var userLexicon = new InMemoryUserLexicon();
        userLexicon.Add("Персональне");
        engine.ConfigureUserLexicon(LanguageCode.UkUa, userLexicon).AssertSuccess();

        // 1. Analyze (telemetry off vs on)
        AnalysisReport noTelemetry = engine.Analyze(new AnalysisCommand("книга Персональне", LanguageCode.UkUa, collectTelemetry: false)).AssertSuccess();
        noTelemetry.Telemetry.Should().BeNull();
        noTelemetry.Statistics.WordCount.Should().Be(2);
        noTelemetry.Diagnostics.Should().ContainSingle().Which.RuleId.Should().Be(_highRule);

        AnalysisReport withTelemetry = engine.Analyze(new AnalysisCommand("книга", LanguageCode.UkUa, collectTelemetry: true)).AssertSuccess();
        withTelemetry.Telemetry.Should().NotBeNull();
        withTelemetry.Telemetry!.TimingsMs.Should().ContainKey("Pipeline.Total");

        // 2. Inspect (full debug snapshot)
        InspectionReport inspected = engine.Inspect(new InspectionCommand("книга", LanguageCode.UkUa)).AssertSuccess();
        inspected.NormalizedText.Should().Be("книга");
        inspected.SourceMapIsIdentity.Should().BeTrue();
        inspected.Paragraphs.Should().ContainSingle();
        inspected.TokenMorphology.Should().ContainSingle();
        inspected.SuppressedDiagnostics.Should().ContainSingle().Which.WinningRuleId.Should().Be(_highRule);
        inspected.SpellCheckTraces.Should().ContainSingle();

        // 3. LookupWord (base lexicon vs user lexicon only vs empty vs missing)
        MorphologyLookupReport baseLookup = engine.LookupWord(LanguageCode.UkUa, "Книги").AssertSuccess();
        baseLookup.Entries.Should().ContainSingle().Which.Lemma.Should().Be("книга");

        MorphologyLookupReport userOnlyLookup = engine.LookupWord(LanguageCode.UkUa, "Персональне").AssertSuccess();
        userOnlyLookup.IsKnownInUserLexicon.Should().BeTrue();
        userOnlyLookup.Entries.Should().BeEmpty();

        engine.LookupWord(LanguageCode.UkUa, "   ").AssertFailure(ErrorType.Validation, "Lexicon.EmptyWord");
        engine.LookupWord(LanguageCode.UkUa, "невідоме").AssertFailure(ErrorType.NotFound, "Lexicon.WordNotFound");

        // 4. GenerateParadigm
        ParadigmReport paradigm = engine.GenerateParadigm(LanguageCode.UkUa, "КНИГА").AssertSuccess();
        paradigm.Forms.Select(static f => f.Form).Should().BeEquivalentTo("книга", "книги");
        engine.GenerateParadigm(LanguageCode.UkUa, "немає").AssertFailure(ErrorType.NotFound, "Lexicon.LemmaNotFound");
    }

    [Fact]
    public async Task CancellationAndDispose_EnforceCleanShutdownSemantics()
    {
        using var engine = new PeroEngine();
        var pack = new StubLanguagePack(LanguageCode.UkUa, "Українська");
        engine.RegisterLanguagePack(pack).AssertSuccess();
        (await engine.InitializeLanguageAsync(LanguageCode.UkUa, new InMemoryResourceProvider())).AssertSuccess();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        engine.Analyze(new AnalysisCommand("текст", LanguageCode.UkUa), cts.Token)
            .AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");

        engine.Inspect(new InspectionCommand("текст", LanguageCode.UkUa), cts.Token)
            .AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");

        engine.Dispose();
        engine.Dispose(); // Idempotent

        engine.IsLanguageInitialized(LanguageCode.UkUa).Should().BeFalse();
        engine.Analyze(new AnalysisCommand("текст", LanguageCode.UkUa)).AssertFailure(ErrorType.NotInitialized, "Engine.Disposed");
        engine.GetCatalog().RegisteredLanguages.Should().BeEmpty();
    }

    private sealed class StubMorphEnricher : IMorphologyEnricher
    {
        public void Enrich(AnalyzedDocument document, IUserLexicon? userLexicon = null, CancellationToken cancellationToken = default) =>
            document.Annotations.SetLayer<IMorphologyLayer>(new StubMorphLayer());

        private sealed class StubMorphLayer : IMorphologyLayer
        {
            public string LayerId => "stub.morph";
            public IReadOnlyList<Pero.Core.Morphology.MorphologicalEntry> GetCandidates(int tokenDocumentIndex) => [];
            public Pero.Core.Morphology.MorphologicalEntry? GetResolved(int tokenDocumentIndex) => null;
            public bool IsKnownWord(int tokenDocumentIndex) => false;
        }
    }

    private sealed class CollidingOverlapAnalyzer : ISentenceAnalyzer
    {
        public string Name => "Colliding";
        public AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;
        public IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
        [
            new RuleDescriptor(_highRule, DiagnosticCategory.Artifact, DiagnosticSeverity.Error, AnalysisScope.Sentence, 90),
            new RuleDescriptor(_lowRule, DiagnosticCategory.Style, DiagnosticSeverity.Info, AnalysisScope.Sentence, 20)
        ];

        public void Analyze(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
        {
            if (sentence.Tokens.Count == 0)
                return;

            Token first = sentence.Tokens[0];
            collector.Report(new Diagnostic(_highRule, DiagnosticCategory.Artifact, DiagnosticSeverity.Error, first.Span, first.Text, [SuggestedFix.Replace(first.Span, "HI")]));
            collector.Report(new Diagnostic(_lowRule, DiagnosticCategory.Style, DiagnosticSeverity.Info, first.Span, first.Text, [SuggestedFix.Replace(first.Span, "LO")]));
        }
    }

    private sealed class StubTracingSpellChecker : ISpellChecker
    {
        public IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
            [new RuleDescriptor(_traceRule, DiagnosticCategory.Spelling, DiagnosticSeverity.Warning, AnalysisScope.Document, 40)];

        public void Check(AnalyzedDocument document, IAnalysisContext context, IDiagnosticCollector collector)
        {
            if (context.IsInspectionMode && document.Tokens.Count > 0)
            {
                Token first = document.Tokens[0];
                context.RecordSpellCheckTrace(new SpellCheckTrace(first.Text, first.Span, false, false, []));
            }
        }
    }
}
