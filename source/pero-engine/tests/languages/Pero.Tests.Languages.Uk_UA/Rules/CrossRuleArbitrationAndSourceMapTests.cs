using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Data.Golden;
using Pero.Testing.Shared.Harnesses;
using Pero.Testing.Shared.Loaders;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Rules;

[Collection(UkrainianEngineCollection.Name)]
public sealed class CrossRuleArbitrationAndSourceMapTests(UkrainianEngineFixture fixture)
    : EngineGoldenTestBase(fixture.Engine, LanguageCode.UkUa)
{
    public static TheoryData<GoldenTestCase, string> Cases
    {
        get
        {
            GoldenTestSuite suite = JsonLoader.LoadSingle<GoldenTestSuite>("TestCases/uk-UA/Rules/Integration/ArbitrationAndSourceMapTests.json");
            var data = new TheoryData<GoldenTestCase, string>();
            foreach (GoldenTestCase testCase in suite.Cases)
                data.Add(testCase, "ArbitrationAndSourceMapTests.json");

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Analyze_EndToEndIntegration_ArbitratesConflictsAndProjectsRawSourceMap(
        GoldenTestCase testCase,
        string fileName) =>
        AssertGolden(targetRuleId: null, testCase, fileName);

    [Fact]
    public void Inspect_CollidingCamelCaseAndHomoglyph_RecordsSuppressedDiagnosticsAndClaimSkips()
    {
        InspectionReport report = fixture.Engine.Inspect(
            new InspectionCommand("МаленькаЛітера і прaво.", LanguageCode.UkUa)).AssertSuccess();

        report.Analysis.Diagnostics.Select(static d => d.RuleId).Should().Equal(
            UkrainianRuleCatalog.SpacingCamelCaseId,
            UkrainianRuleCatalog.ArtifactHomoglyphId);

        report.SuppressedDiagnostics.Should().Contain(s =>
            s.Diagnostic.RuleId == UkrainianRuleCatalog.CaseMixedId &&
            s.WinningRuleId == UkrainianRuleCatalog.SpacingCamelCaseId);

        report.SpellCheckTraces.Should().Contain(t => t.Word == "МаленькаЛітера" && t.SkippedAsClaimed);
        report.SpellCheckTraces.Should().Contain(t => t.Word == "прaво" && t.SkippedAsClaimed);
    }

    [Fact]
    public void Analyze_SequentialFixApplicationOnDirtyRawText_ProducesCleanTextAndConverges()
    {
        const string dirtyRaw = "\uFEFFПривіт\u00A0,  світ\u200B!";
        AnalysisReport firstRun = fixture.Engine.Analyze(new AnalysisCommand(dirtyRaw, LanguageCode.UkUa)).AssertSuccess();

        firstRun.Diagnostics.Should().HaveCount(2);
        DiagnosticVerifier.VerifyUniversalInvariants(dirtyRaw, firstRun.Diagnostics);

        // Apply non-overlapping top fixes descending from back to front
        string current = dirtyRaw;
        foreach (Diagnostic diag in firstRun.Diagnostics.OrderByDescending(static d => d.Span.Start))
            current = DiagnosticVerifier.ApplyFix(current, diag.Fixes[0]);

        current.Should().Be("\uFEFFПривіт, світ\u200B!");

        AnalysisReport recheck = fixture.Engine.Analyze(new AnalysisCommand(current, LanguageCode.UkUa)).AssertSuccess();
        recheck.Diagnostics.Should().BeEmpty();
    }
}
