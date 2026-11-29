using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Arbitration;
using Pero.Engine.Normalization;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Engine.Arbitration;

public sealed class DiagnosticArbiterTests
{
    private static readonly RuleId _highRule = new("TEST_HIGH");
    private static readonly RuleId _midRule = new("TEST_MID");
    private static readonly RuleId _lowRule = new("TEST_LOW");
    private static readonly RuleId _samePrioLong = new("TEST_SAME_A");
    private static readonly RuleId _samePrioShort = new("TEST_SAME_B");

    private static readonly IReadOnlyDictionary<RuleId, RuleDescriptor> _catalog = new Dictionary<RuleId, RuleDescriptor>
    {
        [_highRule] = new(_highRule, DiagnosticCategory.Artifact, DiagnosticSeverity.Error, AnalysisScope.Sentence, 90),
        [_midRule] = new(_midRule, DiagnosticCategory.Spelling, DiagnosticSeverity.Warning, AnalysisScope.Document, 50),
        [_lowRule] = new(_lowRule, DiagnosticCategory.Style, DiagnosticSeverity.Info, AnalysisScope.Sentence, 15),
        [_samePrioLong] = new(_samePrioLong, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 60),
        [_samePrioShort] = new(_samePrioShort, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 60)
    };

    [Fact]
    public void Resolve_EmptyInput_ReturnsEmptyOutcomeImmediately()
    {
        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceWords("тест");
        var arbiter = new DiagnosticArbiter();

        ArbitrationOutcome outcome = arbiter.Resolve(doc, [], _catalog, AnalysisProfile.Default, captureSuppressed: true);

        outcome.Accepted.Should().BeEmpty();
        outcome.Suppressed.Should().BeEmpty();
    }

    [Fact]
    public void Resolve_ProjectsThroughSourceMapAndSlicesExactOriginalText()
    {
        const string rawText = "\uFEFFПр\u00ADивт\u00A0, світ!";
        var normalizer = new StandardTextNormalizer();
        NormalizedTextResult norm = normalizer.Normalize(new SourceText(rawText));
        var doc = new AnalyzedDocument(new SourceText(rawText), norm.NormalizedText, norm.SourceMap, [], [], []);

        // In normalized text "Привт , світ!": "Привт" is [0..5)
        var rawDiag = new Diagnostic(
            _midRule,
            DiagnosticCategory.Spelling,
            DiagnosticSeverity.Warning,
            new TextSpan(0, 5),
            "Привт",
            [SuggestedFix.Replace(new TextSpan(0, 5), "Привіт")]);

        var arbiter = new DiagnosticArbiter();
        ArbitrationOutcome outcome = arbiter.Resolve(doc, [rawDiag], _catalog, AnalysisProfile.Default, captureSuppressed: false);

        outcome.Accepted.Should().ContainSingle();
        Diagnostic projected = outcome.Accepted[0];
        projected.Span.Should().Be(TextSpan.FromBounds(1, 7)); // Skips leading BOM at 0, absorbs interior SHY at 3
        projected.OriginalText.Should().Be("Пр\u00ADивт");
        projected.Fixes[0].Edits[0].Span.Should().Be(TextSpan.FromBounds(1, 7));
        DiagnosticVerifier.VerifyUniversalInvariants(rawText, outcome.Accepted);
    }

    [Fact]
    public void Resolve_DropsNoOpFixesAndAllNoOpDiagnostics_AndWarnsOnUnregisteredRules()
    {
        const string rawText = "10–20 слово";
        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceTokens(rawText);
        var warnings = new List<EngineWarning>();
        var unregisteredId = new RuleId("UNREGISTERED_RULE");

        Diagnostic allNoOpDiag = new(
            _highRule,
            DiagnosticCategory.Typography,
            DiagnosticSeverity.Warning,
            new TextSpan(0, 5),
            "10–20",
            [SuggestedFix.Replace(new TextSpan(0, 5), "10–20")]);

        Diagnostic mixedFixesDiag = new(
            unregisteredId,
            DiagnosticCategory.Style,
            DiagnosticSeverity.Info,
            new TextSpan(6, 5),
            "слово",
            [
                SuggestedFix.Replace(new TextSpan(6, 5), "слово"),
                SuggestedFix.Replace(new TextSpan(6, 5), "слова")
            ]);

        var arbiter = new DiagnosticArbiter(new DiagnosticArbitrationOptions
        {
            DropNoOpFixes = true,
            DropDiagnosticsWhoseFixesAreAllNoOps = true,
            FallbackUnregisteredRulePriority = 10
        });

        ArbitrationOutcome outcome = arbiter.Resolve(
            doc,
            [allNoOpDiag, mixedFixesDiag],
            _catalog,
            AnalysisProfile.Default,
            captureSuppressed: false,
            warnings.Add);

        outcome.Accepted.Should().ContainSingle();
        outcome.Accepted[0].RuleId.Should().Be(unregisteredId);
        outcome.Accepted[0].Fixes.Should().ContainSingle().Which.Edits[0].ReplacementText.Should().Be("слова");

        warnings.Select(static w => w.Code).Should().Contain(["Arbiter.NoOpDiagnosticDropped", "Arbiter.UnregisteredRule"]);
    }

    [Fact]
    public void Resolve_EnforcesPriorityConfidenceLengthDeduplicationAndTouchingIntervals()
    {
        const string rawText = "0123456789abcdefghij";
        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceTokens(rawText);

        var lowConfDup = new Diagnostic(_midRule, DiagnosticCategory.Spelling, DiagnosticSeverity.Warning, new TextSpan(0, 5), "01234", [], confidence: 0.4f);
        var highConfDup = new Diagnostic(_midRule, DiagnosticCategory.Spelling, DiagnosticSeverity.Warning, new TextSpan(0, 5), "01234", [], confidence: 0.9f);
        var highPriorityWinner = new Diagnostic(_highRule, DiagnosticCategory.Artifact, DiagnosticSeverity.Error, new TextSpan(2, 4), "2345", [], confidence: 0.7f);
        var touchingRight = new Diagnostic(_lowRule, DiagnosticCategory.Style, DiagnosticSeverity.Info, new TextSpan(6, 4), "6789", [], confidence: 0.8f);
        var samePrioLonger = new Diagnostic(_samePrioLong, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, new TextSpan(10, 6), "abcdef", [], confidence: 0.8f);
        var samePrioShorter = new Diagnostic(_samePrioShort, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, new TextSpan(12, 3), "cde", [], confidence: 0.8f);

        var arbiter = new DiagnosticArbiter();
        ArbitrationOutcome outcome = arbiter.Resolve(
            doc,
            [lowConfDup, highConfDup, highPriorityWinner, touchingRight, samePrioShorter, samePrioLonger],
            _catalog,
            AnalysisProfile.Default,
            captureSuppressed: true);

        // Accepted: [2..6) _highRule, [6..10) _lowRule (touching, non-overlapping!), [10..16) _samePrioLong
        outcome.Accepted.Select(static d => d.RuleId).Should().Equal(_highRule, _lowRule, _samePrioLong);
        DiagnosticVerifier.VerifyUniversalInvariants(rawText, outcome.Accepted, enforceNonVacuousFixes: false);

        outcome.Suppressed.Should().HaveCount(2);
        outcome.Suppressed.Should().Contain(s => s.Diagnostic.RuleId == _midRule && s.WinningRuleId == _highRule);
        outcome.Suppressed.Should().Contain(s => s.Diagnostic.RuleId == _samePrioShort && s.WinningRuleId == _samePrioLong);
    }

    [Fact]
    public void Resolve_EmptyInsertionSpans_ArbitrateSymmetricallyInBothInsertionOrders()
    {
        const string rawText = "abcdefghij";
        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceTokens(rawText);

        var emptyLowAtStart = new Diagnostic(_lowRule, DiagnosticCategory.Style, DiagnosticSeverity.Info, new TextSpan(5, 0), "", [SuggestedFix.Insert(5, " ")]);
        var spanHighCovering = new Diagnostic(_highRule, DiagnosticCategory.Artifact, DiagnosticSeverity.Error, new TextSpan(5, 3), "fgh", [SuggestedFix.Replace(new TextSpan(5, 3), "FGH")]);
        var emptyHighBefore = new Diagnostic(_highRule, DiagnosticCategory.Artifact, DiagnosticSeverity.Error, new TextSpan(2, 0), "", [SuggestedFix.Insert(2, " ")]);
        var spanLowAfter = new Diagnostic(_lowRule, DiagnosticCategory.Style, DiagnosticSeverity.Info, new TextSpan(2, 3), "cde", [SuggestedFix.Replace(new TextSpan(2, 3), "CDE")]);
        var disjointTouchBefore = new Diagnostic(_midRule, DiagnosticCategory.Spelling, DiagnosticSeverity.Warning, new TextSpan(8, 2), "ij", [SuggestedFix.Replace(new TextSpan(8, 2), "IJ")]);
        var emptyAt8 = new Diagnostic(_lowRule, DiagnosticCategory.Style, DiagnosticSeverity.Info, new TextSpan(8, 0), "", [SuggestedFix.Insert(8, " ")]);

        var arbiter = new DiagnosticArbiter();
        ArbitrationOutcome outcome = arbiter.Resolve(
            doc,
            [emptyLowAtStart, spanHighCovering, emptyHighBefore, spanLowAfter, disjointTouchBefore, emptyAt8],
            _catalog,
            AnalysisProfile.Default,
            captureSuppressed: true);

        // Winners: emptyHighBefore [2..2), spanHighCovering [5..8), disjointTouchBefore [8..10)
        outcome.Accepted.Select(static d => d.Span).Should().Equal(new TextSpan(2, 0), new TextSpan(5, 3), new TextSpan(8, 2));
        outcome.Suppressed.Should().HaveCount(3);
    }

    [Fact]
    public void Resolve_AppliesProfileOverridesDisabledRulesAndMaxSuggestionsCap()
    {
        const string rawText = "слово тест";
        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceTokens(rawText);

        var profile = new AnalysisProfile(
            disabledRules: new HashSet<RuleId> { _lowRule },
            severityOverrides: new Dictionary<RuleId, DiagnosticSeverity> { [_midRule] = DiagnosticSeverity.Error },
            maxSuggestionsPerDiagnostic: 2);

        Diagnostic midDiag = new(
            _midRule,
            DiagnosticCategory.Spelling,
            DiagnosticSeverity.Warning,
            new TextSpan(0, 5),
            "слово",
            [
                SuggestedFix.Replace(new TextSpan(0, 5), "слові"),
                SuggestedFix.Replace(new TextSpan(0, 5), "слова"),
                SuggestedFix.Replace(new TextSpan(0, 5), "слову")
            ]);

        Diagnostic lowDiag = new(_lowRule, DiagnosticCategory.Style, DiagnosticSeverity.Info, new TextSpan(6, 4), "тест", []);

        var arbiter = new DiagnosticArbiter();
        ArbitrationOutcome outcome = arbiter.Resolve(doc, [midDiag, lowDiag], _catalog, profile, captureSuppressed: false);

        outcome.Accepted.Should().ContainSingle();
        outcome.Accepted[0].Severity.Should().Be(DiagnosticSeverity.Error);
        outcome.Accepted[0].Fixes.Should().HaveCount(2);
    }
}
