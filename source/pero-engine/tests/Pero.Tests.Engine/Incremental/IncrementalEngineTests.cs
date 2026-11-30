using Pero.Core.Common.Errors;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Engine;
using Pero.Engine.Incremental;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Engine.Incremental;

public sealed class IncrementalEngineTests
{
    private static readonly RuleId _badWordRule = new("STUB_BAD_WORD");

    [Fact]
    public async Task AnalyzeIncremental_SupportsFullDeltaResyncAndCooperativeBudgetContinuation()
    {
        using var engine = new PeroEngine();
        var pack = new StubLanguagePack(LanguageCode.UkUa, "Українська")
        {
            Rules = [new RuleDescriptor(_badWordRule, DiagnosticCategory.Spelling, DiagnosticSeverity.Error, AnalysisScope.Sentence, 50)],
            ConfigurePipeline = b => b.AddAnalyzer(new FlagWordAnalyzer("помилка"))
        };

        engine.RegisterLanguagePack(pack).AssertSuccess();
        (await engine.InitializeLanguageAsync(LanguageCode.UkUa, new InMemoryResourceProvider())).AssertSuccess();

        const string initial =
            "Перший абзац без проблем.\n\n" +
            "Другий абзац містить помилка тут.\n\n" +
            "Третій абзац теж має помилка в кінці.";

        // Tiny budget forces progressive multi-step continuation prioritizing caret in chunk 2!
        IncrementalAnalysisReport step1 = engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey: "tab-1",
            baseVersion: 0,
            targetVersion: 1,
            mode: IncrementalSyncMode.Full,
            language: LanguageCode.UkUa,
            fullText: initial,
            viewport: new ViewportHint(initial.Length - 5, initial.Length - 20, initial.Length),
            timeBudgetMs: 0.0001,
            collectTelemetry: true)).AssertSuccess();

        step1.ResyncRequired.Should().BeFalse();
        step1.AppliedVersion.Should().Be(1);
        step1.IsComplete.Should().BeFalse();
        step1.ProcessedChunksCount.Should().Be(1);
        step1.PendingChunksCount.Should().Be(2);
        step1.Diagnostics.Should().ContainSingle(d => d.Span.Start > initial.LastIndexOf("Третій", StringComparison.Ordinal));

        // Continue until complete
        IncrementalAnalysisReport current = step1;
        int guard = 0;
        while (!current.IsComplete && guard++ < 10)
        {
            current = engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
                sessionKey: "tab-1",
                baseVersion: 1,
                targetVersion: 1,
                mode: IncrementalSyncMode.Continue,
                language: LanguageCode.UkUa,
                timeBudgetMs: 0.0001)).AssertSuccess();
        }

        current.IsComplete.Should().BeTrue();
        current.PendingChunksCount.Should().Be(0);
        current.Diagnostics.Should().HaveCount(2);
        DiagnosticVerifier.VerifyUniversalInvariants(initial, current.Diagnostics);

        // Apply valid Delta in chunk 0 -> chunks 1 & 2 remain cached!
        const string edited =
            "Перший оновлений абзац без проблем.\n\n" +
            "Другий абзац містить помилка тут.\n\n" +
            "Третій абзац теж має помилка в кінці.";

        IncrementalAnalysisReport afterDelta = engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey: "tab-1",
            baseVersion: 1,
            targetVersion: 2,
            mode: IncrementalSyncMode.Delta,
            language: LanguageCode.UkUa,
            edit: new IncrementalEdit(start: 7, deleteLength: 0, insertedText: "оновлений "),
            expectedRawLength: edited.Length,
            expectedFnv1a32: Fnv1aHash.Compute32(edited.AsSpan()),
            timeBudgetMs: 100.0)).AssertSuccess();

        afterDelta.ResyncRequired.Should().BeFalse();
        afterDelta.IsComplete.Should().BeTrue();
        afterDelta.AppliedVersion.Should().Be(2);
        afterDelta.ProcessedChunksCount.Should().Be(1, "only chunk 0 was dirty; chunks 1 and 2 must be reused");
        afterDelta.Diagnostics.Should().HaveCount(2);
        DiagnosticVerifier.VerifyUniversalInvariants(edited, afterDelta.Diagnostics);

        // Desync (wrong baseVersion or hash) -> triggers clean ResyncRequired without throwing
        IncrementalAnalysisReport desynced = engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey: "tab-1",
            baseVersion: 99,
            targetVersion: 100,
            mode: IncrementalSyncMode.Delta,
            language: LanguageCode.UkUa,
            edit: new IncrementalEdit(0, 0, "x"))).AssertSuccess();

        desynced.ResyncRequired.Should().BeTrue();
        desynced.IsComplete.Should().BeFalse();

        // Missing session -> ResyncRequired
        IncrementalAnalysisReport unknownSession = engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey: "missing-session",
            baseVersion: 1,
            targetVersion: 2,
            mode: IncrementalSyncMode.Delta,
            language: LanguageCode.UkUa,
            edit: new IncrementalEdit(0, 0, "x"))).AssertSuccess();

        unknownSession.ResyncRequired.Should().BeTrue();
    }

    [Fact]
    public async Task AnalyzeIncremental_ConcurrentSessionsAndDispose_BehaveSafely()
    {
        using var engine = new PeroEngine();
        var pack = new StubLanguagePack(LanguageCode.UkUa, "Українська")
        {
            Rules = [new RuleDescriptor(_badWordRule, DiagnosticCategory.Spelling, DiagnosticSeverity.Error, AnalysisScope.Sentence, 50)],
            ConfigurePipeline = b => b.AddAnalyzer(new FlagWordAnalyzer("помилка"))
        };
        engine.RegisterLanguagePack(pack).AssertSuccess();
        (await engine.InitializeLanguageAsync(LanguageCode.UkUa, new InMemoryResourceProvider())).AssertSuccess();

        Task[] workers = Enumerable.Range(0, 12)
            .Select(id => Task.Run(() =>
            {
                string key = $"worker-{id}";
                const string text = "Абзац перший.\n\nТут помилка.\n\nАбзац третій.";
                IncrementalAnalysisReport r1 = engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
                    key, 0, 1, IncrementalSyncMode.Full, LanguageCode.UkUa, fullText: text, timeBudgetMs: 100.0)).AssertSuccess();
                r1.Diagnostics.Should().ContainSingle();
            }))
            .ToArray();

        await Task.WhenAll(workers);

        engine.Dispose();
        engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            "after-dispose", 0, 1, IncrementalSyncMode.Full, LanguageCode.UkUa, fullText: "тест"))
            .AssertFailure(ErrorType.NotInitialized, "Engine.Disposed");
    }

    private sealed class FlagWordAnalyzer(string targetWord) : ISentenceAnalyzer
    {
        public string Name => "FlagWord";
        public AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;
        public IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
            [new RuleDescriptor(_badWordRule, DiagnosticCategory.Spelling, DiagnosticSeverity.Error, AnalysisScope.Sentence, 50)];

        public void Analyze(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
        {
            foreach (Token token in sentence.Tokens)
            {
                if (token.Kind == TokenKind.Word &&
                    string.Equals(token.NormalizedText, targetWord, StringComparison.Ordinal))
                {
                    collector.Report(new Diagnostic(
                        _badWordRule,
                        DiagnosticCategory.Spelling,
                        DiagnosticSeverity.Error,
                        token.Span,
                        token.Text,
                        [SuggestedFix.Replace(token.Span, "виправлення")]));
                }
            }
        }
    }
}
