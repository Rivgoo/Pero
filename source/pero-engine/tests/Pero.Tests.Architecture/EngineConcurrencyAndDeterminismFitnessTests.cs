using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Engine;
using Pero.Engine.Data.Lexicon;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Architecture;

public sealed class EngineConcurrencyAndDeterminismFitnessTests
{
    private static readonly string[] _workloadInputs =
    [
        "\uFEFFПр\u00ADивт\u00A0,  світ\u200B!",
        "МаленькаЛітера і прaво та привітсвіт.",
        "Він сказав: «Перше речення. Друге речення.»",
        "Це про-\nграма для перевірки 10–20 та 10-20 і 100грн.",
        "Він говорить по-українськи у м. Київ та ;bnnz.",
        "Завантажте document.pdf або виконайте SELECT * FROM Users WHERE Id = 1; сьогодні.",
        "Використовуйте iPhone, GitHub, ПриватБанк, her, key, 3D, 4K, 5G, 16px.",
        "Книга книга і я пішов я пішов, але ледь ледь видно!!!"
    ];

    [Fact]
    public async Task SharedPeroEngine_UnderSixteenConcurrentWorkers_ProducesBitIdenticalDiagnosticsAndInspections()
    {
        using var engine = new PeroEngine();
        engine.RegisterLanguagePack(new UkrainianLanguagePack()).AssertSuccess();
        (await engine.InitializeLanguageAsync(
            LanguageCode.UkUa,
            UkrainianLanguagePack.CreateEmbeddedResourceProvider())).AssertSuccess();

        var userLexicon = new InMemoryUserLexicon();
        userLexicon.Add("КастомнеСлово");
        engine.ConfigureUserLexicon(LanguageCode.UkUa, userLexicon).AssertSuccess();

        var baselineAnalyses = new Dictionary<string, IReadOnlyList<Diagnostic>>(StringComparer.Ordinal);
        var baselineInspections = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (string text in _workloadInputs)
        {
            AnalysisReport report = engine.Analyze(new AnalysisCommand(text, LanguageCode.UkUa, collectTelemetry: true)).AssertSuccess();
            DiagnosticVerifier.VerifyUniversalInvariants(text, report.Diagnostics);
            baselineAnalyses[text] = report.Diagnostics;

            InspectionReport inspection = engine.Inspect(new InspectionCommand(text, LanguageCode.UkUa)).AssertSuccess();
            DiagnosticVerifier.VerifyUniversalInvariants(text, inspection.Analysis.Diagnostics);
            baselineInspections[text] = inspection.SuppressedDiagnostics.Count;
        }

        Task[] workers = Enumerable.Range(0, 16)
            .Select(workerId => Task.Run(() =>
            {
                for (int round = 0; round < 6; round++)
                {
                    string input = _workloadInputs[(workerId + round) % _workloadInputs.Length];

                    AnalysisReport actualAnalysis = engine.Analyze(
                        new AnalysisCommand(input, LanguageCode.UkUa, collectTelemetry: (round & 1) == 0)).AssertSuccess();

                    DiagnosticVerifier.VerifyUniversalInvariants(input, actualAnalysis.Diagnostics);
                    AssertDiagnosticsIdentical(actualAnalysis.Diagnostics, baselineAnalyses[input]);

                    InspectionReport actualInspection = engine.Inspect(
                        new InspectionCommand(input, LanguageCode.UkUa)).AssertSuccess();

                    AssertDiagnosticsIdentical(actualInspection.Analysis.Diagnostics, baselineAnalyses[input]);
                    actualInspection.SuppressedDiagnostics.Count.Should().Be(baselineInspections[input]);
                }
            }))
            .ToArray();

        await Task.WhenAll(workers);
    }

    [Fact]
    public async Task SteadyStateAnalysis_NeverRebuildsLanguageRuntimeOnSubsequentCalls()
    {
        using var engine = new PeroEngine();
        var stubPack = new StubLanguagePack(LanguageCode.EnUs, "English");
        engine.RegisterLanguagePack(stubPack).AssertSuccess();

        var provider = new InMemoryResourceProvider();
        (await engine.InitializeLanguageAsync(LanguageCode.EnUs, provider)).AssertSuccess();
        stubPack.BuildInvocationCount.Should().Be(1);

        for (int i = 0; i < 50; i++)
        {
            engine.Analyze(new AnalysisCommand("Hello world.", LanguageCode.EnUs)).AssertSuccess();
            engine.Inspect(new InspectionCommand("Hello world.", LanguageCode.EnUs)).AssertSuccess();
        }

        stubPack.BuildInvocationCount.Should().Be(1, "CompiledPipeline and LanguageRuntime must be built strictly once per initialization");
    }

    private static void AssertDiagnosticsIdentical(
        IReadOnlyList<Diagnostic> actual,
        IReadOnlyList<Diagnostic> expected)
    {
        actual.Should().HaveSameCount(expected);

        for (int i = 0; i < expected.Count; i++)
        {
            actual[i].RuleId.Should().Be(expected[i].RuleId);
            actual[i].Category.Should().Be(expected[i].Category);
            actual[i].Severity.Should().Be(expected[i].Severity);
            actual[i].Span.Should().Be(expected[i].Span);
            actual[i].OriginalText.Should().Be(expected[i].OriginalText);
            actual[i].Fixes.Should().HaveSameCount(expected[i].Fixes);
        }
    }
}
