using System.Globalization;
using System.Text;
using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Loaders;
using Pero.Tests.Languages.Uk_UA.Fixtures;
using Xunit.Abstractions;

namespace Pero.Tests.Languages.Uk_UA.Components.Spelling;

[Collection(UkrainianEngineCollection.Name)]
public sealed class UkrainianSpellCheckerTests(UkrainianEngineFixture fixture, ITestOutputHelper output)
{
    [Fact]
    public void DeterministicBenchmarks_ShouldAchieveHighTop1AndTop3Accuracy()
    {
        SpellingTestSuite suite = JsonLoader.LoadSingle<SpellingTestSuite>(
            "TestCases/uk-UA/SpellChecking/DeterministicSpellingBenchmarks.json");

        BenchmarkSummary summary = EvaluateSuite("DETERMINISTIC SPELLING BENCHMARK", suite.Cases);

        summary.Top1Accuracy.Should().BeGreaterThanOrEqualTo(0.65, summary.ReportText);
        summary.Top3Accuracy.Should().BeGreaterThanOrEqualTo(0.7, summary.ReportText);
        summary.MeanReciprocalRank.Should().BeGreaterThanOrEqualTo(0.7, summary.ReportText);
    }

    [Fact]
    public void CorpusGeneratedSuite_ShouldReachAccuracyThresholdAndReportStratifiedMetrics()
    {
        List<SpellingTestCase> testCases = [];
        foreach ((SpellingTestSuite suite, _) in JsonLoader.Load<SpellingTestSuite>("TestCases/uk-UA/SpellChecking"))
        {
            if (suite.Description is null)
                testCases.AddRange(suite.Cases);
        }

        testCases.Should().NotBeEmpty();

        BenchmarkSummary summary = EvaluateSuite("CORPUS GENERATED SPELLING BENCHMARK", testCases);
        summary.Top3Accuracy.Should().BeGreaterThanOrEqualTo(0.70, $"Top-3 Accuracy must be >= 70%.\n{summary.ReportText}");
    }

    private BenchmarkSummary EvaluateSuite(string title, List<SpellingTestCase> testCases)
    {
        int total = testCases.Count;
        int top1Hits = 0;
        int top3Hits = 0;
        double mrrSum = 0d;

        var categoryStats = new Dictionary<string, (int Total, int Top1, int Top3)>(StringComparer.Ordinal);
        var failureLog = new StringBuilder();

        foreach (SpellingTestCase testCase in testCases)
        {
            AnalysisReport report = fixture.Engine.Analyze(new AnalysisCommand(testCase.Input, LanguageCode.UkUa)).AssertSuccess();
            DiagnosticVerifier.VerifyUniversalInvariants(testCase.Input, report.Diagnostics);

            string category = testCase.ResolveCategory();
            if (!categoryStats.TryGetValue(category, out var stat))
                stat = (0, 0, 0);

            int rank = FindExpectedSuggestionRank(report.Diagnostics, testCase.Expected);

            bool hitTop1 = rank == 0;
            bool hitTop3 = rank is >= 0 and <= 2;

            if (hitTop1)
                top1Hits++;
            if (hitTop3)
                top3Hits++;

            if (rank >= 0)
                mrrSum += 1.0d / (rank + 1);

            categoryStats[category] = (stat.Total + 1, stat.Top1 + (hitTop1 ? 1 : 0), stat.Top3 + (hitTop3 ? 1 : 0));

            if (!hitTop3)
            {
                string actualList = FormatSuggestions(report.Diagnostics);
                string status = rank == -1 ? "NOT FOUND" : string.Create(CultureInfo.InvariantCulture, $"RANK {rank + 1}");
                failureLog.AppendLine(
                    CultureInfo.InvariantCulture,
                    $"FAIL | {testCase.Name,-35} | In: {testCase.Input,-28} | Exp: {testCase.Expected,-14} | {status,-12} | {actualList}");
            }
        }

        double top1Acc = (double)top1Hits / total;
        double top3Acc = (double)top3Hits / total;
        double mrr = mrrSum / total;

        var reportSb = new StringBuilder();
        reportSb.AppendLine(CultureInfo.InvariantCulture, $"\n=== {title} ===");
        reportSb.AppendLine(
            CultureInfo.InvariantCulture,
            $"Total Cases: {total:N0} | Top-1: {top1Acc:P2} ({top1Hits}) | Top-3: {top3Acc:P2} ({top3Hits}) | MRR: {mrr:F4}");
        reportSb.AppendLine("--- Category Breakdown ---");

        foreach ((string cat, (int catTotal, int catT1, int catT3)) in categoryStats.OrderByDescending(static kv => kv.Value.Total))
        {
            reportSb.AppendLine(
                CultureInfo.InvariantCulture,
                $"  {cat,-42} | N={catTotal,4} | Top-1={(double)catT1 / catTotal,6:P1} | Top-3={(double)catT3 / catTotal,6:P1}");
        }

        if (failureLog.Length > 0)
        {
            reportSb.AppendLine("--- Sample Misses ---");
            string[] lines = failureLog.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < Math.Min(lines.Length, 30); i++)
                reportSb.AppendLine("  " + lines[i].TrimEnd('\r'));
        }

        reportSb.AppendLine(new string('=', 60));
        string text = reportSb.ToString();
        output.WriteLine(text);

        return new BenchmarkSummary(top1Acc, top3Acc, mrr, text);
    }

    private static int FindExpectedSuggestionRank(IReadOnlyList<Diagnostic> diagnostics, string expected)
    {
        for (int d = 0; d < diagnostics.Count; d++)
        {
            Diagnostic diag = diagnostics[d];
            if (diag.Category is not DiagnosticCategory.Spelling and not DiagnosticCategory.Artifact &&
                diag.RuleId != UkrainianRuleCatalog.SpellingErrorId)
            {
                continue;
            }

            for (int f = 0; f < diag.Fixes.Count; f++)
            {
                SuggestedFix fix = diag.Fixes[f];
                string replacement = string.Join(string.Empty, fix.Edits.Select(static e => e.ReplacementText));
                if (string.Equals(replacement, expected, StringComparison.Ordinal))
                    return f;
            }
        }

        return -1;
    }

    private static string FormatSuggestions(IReadOnlyList<Diagnostic> diagnostics)
    {
        Diagnostic? primary = diagnostics.FirstOrDefault(static d => d.Category is DiagnosticCategory.Spelling or DiagnosticCategory.Artifact)
            ?? (diagnostics.Count > 0 ? diagnostics[0] : null);

        if (primary is null)
            return "[NO DIAGNOSTICS]";

        IEnumerable<string> labels = primary.Fixes.Select(static f =>
            string.Join(string.Empty, f.Edits.Select(static e => e.ReplacementText)));
        return string.Create(CultureInfo.InvariantCulture, $"[{primary.RuleId}: {string.Join(", ", labels)}]");
    }

    private readonly record struct BenchmarkSummary(
        double Top1Accuracy,
        double Top3Accuracy,
        double MeanReciprocalRank,
        string ReportText);
}
