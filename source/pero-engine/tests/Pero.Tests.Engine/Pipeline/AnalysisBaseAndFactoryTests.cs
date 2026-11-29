using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Engine.Observability;
using Pero.Engine.Pipeline;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Engine.Pipeline;

public sealed class AnalysisBaseAndFactoryTests
{
    private static readonly RuleId _ruleId = new("BASE_TEST_RULE");
    private static readonly RuleDescriptor _rule = new(_ruleId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 50);

    [Fact]
    public void BaseAnalyzers_SkipEmptyScopes_ReportEnabledRules_AndGuardUndeclaredRuleLookup()
    {
        var sentenceAnalyzer = new SampleSentenceAnalyzer();
        var paragraphAnalyzer = new SampleParagraphAnalyzer();
        var documentAnalyzer = new SampleDocumentAnalyzer();

        AnalyzedDocument emptyDoc = TestDocumentFactory.FromSingleSentenceTokens(string.Empty);
        var emptyParagraph = new Paragraph(0, [], 0, 0, [], 0, 0);
        var emptySentence = new Sentence(0, 0, [], 0, 0);

        var context = new AnalysisExecutionContext(
            new SourceText(string.Empty),
            AnalysisProfile.Default,
            null,
            new Dictionary<RuleId, RuleDescriptor> { [_ruleId] = _rule },
            NullTelemetryCollector.Instance,
            NullPeroLogger.Instance,
            false,
            CancellationToken.None);

        sentenceAnalyzer.Analyze(emptySentence, context, context.Collector);
        paragraphAnalyzer.Analyze(emptyParagraph, context, context.Collector);
        documentAnalyzer.Analyze(emptyDoc, context, context.Collector);
        context.RawDiagnostics.Should().BeEmpty();

        AnalyzedDocument nonEmptyDoc = TestDocumentFactory.FromSingleSentenceWords("слово", "два");
        sentenceAnalyzer.Analyze(nonEmptyDoc.Sentences[0], context, context.Collector);
        context.RawDiagnostics.Should().ContainSingle();
        context.RawDiagnostics[0].OriginalText.Should().Be("слово два");
        context.RawDiagnostics[0].SourceAnalyzer.Should().Be("SampleSentence");

        ((Action)(() => sentenceAnalyzer.TriggerUnknownRule(nonEmptyDoc.Tokens[0], context.Collector)))
            .Should().ThrowExactly<KeyNotFoundException>();
    }

    [Fact]
    public void DiagnosticFactory_HandlesTokenChunksAndOutOfBoundsSpanFallback()
    {
        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceWords("перше", "друге");
        DiagnosticFactory.ExtractOriginalText([doc.Tokens[0]]).Should().Be("перше");
        DiagnosticFactory.ExtractOriginalText(doc.Tokens).Should().Be("перше друге");

        Diagnostic outOfBounds = DiagnosticFactory.FromSpan(_rule, new TextSpan(10, 5), "abc", []);
        outOfBounds.OriginalText.Should().BeEmpty();
    }

    private sealed class SampleSentenceAnalyzer : BaseSentenceAnalyzer
    {
        public override string Name => "SampleSentence";
        public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } = [_rule];

        public void TriggerUnknownRule(Token token, IDiagnosticCollector collector) =>
            ReportReplacement(collector, token, new RuleId("UNDECLARED"), "x");

        protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector) =>
            ReportReplacement(collector, sentence.Tokens, _ruleId, "заміна");
    }

    private sealed class SampleParagraphAnalyzer : BaseParagraphAnalyzer
    {
        public override string Name => "SampleParagraph";
        public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } = [_rule];
        protected override void Execute(Paragraph paragraph, IAnalysisContext context, IDiagnosticCollector collector) { }
    }

    private sealed class SampleDocumentAnalyzer : BaseDocumentAnalyzer
    {
        public override string Name => "SampleDocument";
        public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } = [_rule];
        protected override void Execute(AnalyzedDocument document, IAnalysisContext context, IDiagnosticCollector collector) { }
    }
}
