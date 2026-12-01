using System.Diagnostics;
using System.Globalization;
using System.Text;
using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Languages.Uk_UA.Benchmarks;

public sealed record TypoBenchmarkReport(
    int TotalCases,
    int ScorableCorrectionCases,
    int AbstentionCases,
    double Top1Accuracy,
    double Top3Accuracy,
    double MeanReciprocalRank,
    double AbstentionAccuracy,
    double ConvergenceRate,
    double P95LatencyMs,
    IReadOnlyDictionary<string, double> DomainTop1Accuracy,
    string FormattedReport);

public sealed record NegativeImmunityReport(
    int TotalSentences,
    int TotalTokensEvaluated,
    int FalsePositiveDiagnostics,
    double FalsePositiveRate,
    string FormattedReport);

/// <summary>
/// Stratified evaluator executing <see cref="IPeroEngine.Analyze"/> over multi-domain benchmark suites,
/// enforcing universal invariants, measuring Top-1, Top-3, MRR, Abstention, Convergence, FPR, and P95 latency.
/// </summary>
public sealed class TypoBenchmarkEvaluator(IPeroEngine engine)
{
    private readonly IPeroEngine _engine = engine ?? throw new ArgumentNullException(nameof(engine));

    public TypoBenchmarkReport Evaluate(string title, IReadOnlyList<TypoBenchmarkCase> cases)
    {
        ArgumentNullException.ThrowIfNull(cases);

        int scorable = 0;
        int top1Hits = 0;
        int top3Hits = 0;
        double mrrSum = 0d;

        int abstentionTotal = 0;
        int abstentionHits = 0;

        int convergenceChecked = 0;
        int convergencePassed = 0;

        var latenciesMs = new List<double>(cases.Count);
        var domainCounts = new Dictionary<string, (int Total, int Top1, int Top3)>(StringComparer.Ordinal);
        var failures = new List<string>();
        var sw = new Stopwatch();

        foreach (TypoBenchmarkCase tc in cases)
        {
            sw.Restart();
            AnalysisReport report = _engine.Analyze(new AnalysisCommand(tc.Input, LanguageCode.UkUa)).AssertSuccess();
            sw.Stop();
            latenciesMs.Add(sw.Elapsed.TotalMilliseconds);

            DiagnosticVerifier.VerifyUniversalInvariants(tc.Input, report.Diagnostics);

            if (tc.ExpectAbstention)
            {
                abstentionTotal++;
                Diagnostic? match = report.Diagnostics.FirstOrDefault(d =>
                    string.Equals(d.OriginalText, tc.TargetSpanText, StringComparison.Ordinal));

                bool abstained = match is not null &&
                                 match.RuleId == UkrainianRuleCatalog.SpellingUnknownWordId &&
                                 match.Fixes.Count == 0;

                if (abstained)
                    abstentionHits++;
                else
                    failures.Add($"ABSTAIN FAIL | {tc.Id} ({tc.ErrorClassId}) | '{tc.TargetSpanText}' | Got: {FormatDiags(report.Diagnostics)}");

                continue;
            }

            scorable++;
            if (!domainCounts.TryGetValue(tc.Domain, out var dStat))
                dStat = (0, 0, 0);

            (int rank, Diagnostic? matchedDiag) = FindBestRank(tc, report.Diagnostics);
            bool hit1 = rank == 0;
            bool hit3 = rank is >= 0 and <= 2;

            if (hit1)
                top1Hits++;
            if (hit3)
                top3Hits++;
            if (rank >= 0)
                mrrSum += 1.0d / (rank + 1);

            domainCounts[tc.Domain] = (dStat.Total + 1, dStat.Top1 + (hit1 ? 1 : 0), dStat.Top3 + (hit3 ? 1 : 0));

            if (hit1 && tc.VerifyConvergence && matchedDiag is not null && matchedDiag.Fixes.Count > 0)
            {
                convergenceChecked++;
                string afterFix = DiagnosticVerifier.ApplyFix(tc.Input, matchedDiag.Fixes[0]);
                bool exactApplyOk = tc.MustApplyCleanlyTo is null || string.Equals(afterFix, tc.MustApplyCleanlyTo, StringComparison.Ordinal);

                AnalysisReport recheck = _engine.Analyze(new AnalysisCommand(afterFix, LanguageCode.UkUa)).AssertSuccess();
                DiagnosticVerifier.VerifyUniversalInvariants(afterFix, recheck.Diagnostics);
                bool noReFire = !recheck.Diagnostics.Any(d => d.RuleId == matchedDiag.RuleId && d.Span.OverlapsWith(matchedDiag.Span));

                if (exactApplyOk && noReFire)
                    convergencePassed++;
                else
                    failures.Add($"CONVERGE FAIL | {tc.Id} ({tc.ErrorClassId}) | After: '{afterFix}' | Exp: '{tc.MustApplyCleanlyTo}'");
            }

            if (!hit1)
            {
                failures.Add(
                    $"MISS (Rank={(rank < 0 ? "NONE" : (rank + 1).ToString(CultureInfo.InvariantCulture))}) | {tc.Id} ({tc.ErrorClassId}) | " +
                    $"In: '{tc.Input}' | Exp: '{tc.ExpectedTop1}' | Got: {FormatDiags(report.Diagnostics)}");
            }
        }

        double top1Acc = scorable > 0 ? (double)top1Hits / scorable : 1.0d;
        double top3Acc = scorable > 0 ? (double)top3Hits / scorable : 1.0d;
        double mrr = scorable > 0 ? mrrSum / scorable : 1.0d;
        double abstainAcc = abstentionTotal > 0 ? (double)abstentionHits / abstentionTotal : 1.0d;
        double convRate = convergenceChecked > 0 ? (double)convergencePassed / convergenceChecked : 1.0d;

        latenciesMs.Sort();
        double p95Ms = latenciesMs.Count > 0 ? latenciesMs[(int)Math.Min(latenciesMs.Count - 1, Math.Floor(latenciesMs.Count * 0.95))] : 0d;

        var domainTop1 = new Dictionary<string, double>(StringComparer.Ordinal);
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"\n=== {title} ===");
        sb.AppendLine(
            CultureInfo.InvariantCulture,
            $"Total: {cases.Count} | Scorable: {scorable} | Top-1: {top1Acc:P2} ({top1Hits}/{scorable}) | " +
            $"Top-3: {top3Acc:P2} ({top3Hits}/{scorable}) | MRR: {mrr:F4} | Abstain: {abstainAcc:P1} | Conv: {convRate:P1} | P95: {p95Ms:F3} ms");
        sb.AppendLine("--- Per-Domain Breakdown ---");

        foreach ((string domain, (int total, int t1, int t3)) in domainCounts.OrderBy(static kv => kv.Key, StringComparer.Ordinal))
        {
            double dTop1 = (double)t1 / total;
            domainTop1[domain] = dTop1;
            sb.AppendLine(
                CultureInfo.InvariantCulture,
                $"  Domain {domain,-3} | N={total,4} | Top-1={dTop1,6:P1} | Top-3={(double)t3 / total,6:P1}");
        }

        if (failures.Count > 0)
        {
            sb.AppendLine("--- Sample Misses ---");
            for (int i = 0; i < Math.Min(failures.Count, 30); i++)
                sb.AppendLine("  " + failures[i]);
        }

        sb.AppendLine(new string('=', 72));

        return new TypoBenchmarkReport(
            cases.Count,
            scorable,
            abstentionTotal,
            top1Acc,
            top3Acc,
            mrr,
            abstainAcc,
            convRate,
            p95Ms,
            domainTop1,
            sb.ToString());
    }

    public NegativeImmunityReport EvaluateNegativeImmunity(string title, IReadOnlyList<NegativeImmunityCase> cases)
    {
        ArgumentNullException.ThrowIfNull(cases);

        int totalWords = 0;
        int falsePositives = 0;
        var fpLog = new List<string>();

        foreach (NegativeImmunityCase nc in cases)
        {
            AnalysisReport report = _engine.Analyze(new AnalysisCommand(nc.Input, LanguageCode.UkUa)).AssertSuccess();
            DiagnosticVerifier.VerifyUniversalInvariants(nc.Input, report.Diagnostics);
            totalWords += Math.Max(1, report.Statistics.WordCount);

            foreach (Diagnostic d in report.Diagnostics)
            {
                if (nc.AllowStyleInfoOnly && d.Severity == DiagnosticSeverity.Info)
                    continue;

                falsePositives++;
                fpLog.Add($"FP | {nc.Id} ({nc.Category}) | [{d.RuleId}] '{d.OriginalText}' in '{nc.Input}'");
            }
        }

        double fpr = totalWords > 0 ? (double)falsePositives / totalWords : 0d;
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"\n=== {title} ===");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Sentences: {cases.Count} | Words: {totalWords} | False Positives: {falsePositives} | FPR: {fpr:P3}");
        for (int i = 0; i < Math.Min(fpLog.Count, 20); i++)
            sb.AppendLine("  " + fpLog[i]);
        sb.AppendLine(new string('=', 72));

        return new NegativeImmunityReport(cases.Count, totalWords, falsePositives, fpr, sb.ToString());
    }

    private static (int Rank, Diagnostic? MatchedDiagnostic) FindBestRank(
        TypoBenchmarkCase tc,
        IReadOnlyList<Diagnostic> diagnostics)
    {
        for (int d = 0; d < diagnostics.Count; d++)
        {
            Diagnostic diag = diagnostics[d];
            if (!string.IsNullOrEmpty(tc.TargetSpanText) &&
                !string.Equals(diag.OriginalText, tc.TargetSpanText, StringComparison.Ordinal))
            {
                continue;
            }

            for (int f = 0; f < diag.Fixes.Count; f++)
            {
                SuggestedFix fix = diag.Fixes[f];
                string combinedReplacement = string.Join(string.Empty, fix.Edits.Select(static e => e.ReplacementText));
                string applied = DiagnosticVerifier.ApplyFix(tc.Input, fix);

                if (MatchesExpected(tc, combinedReplacement, applied))
                    return (f, diag);
            }
        }

        // Secondary pass across all diagnostics if target span expanded slightly (e.g., punctuation + word)
        for (int d = 0; d < diagnostics.Count; d++)
        {
            Diagnostic diag = diagnostics[d];
            for (int f = 0; f < diag.Fixes.Count; f++)
            {
                SuggestedFix fix = diag.Fixes[f];
                string combinedReplacement = string.Join(string.Empty, fix.Edits.Select(static e => e.ReplacementText));
                string applied = DiagnosticVerifier.ApplyFix(tc.Input, fix);

                if (MatchesExpected(tc, combinedReplacement, applied))
                    return (f, diag);
            }
        }

        return (-1, null);
    }

    private static bool MatchesExpected(TypoBenchmarkCase tc, string replacement, string appliedSentence)
    {
        if (tc.MustApplyCleanlyTo is not null &&
            string.Equals(appliedSentence, tc.MustApplyCleanlyTo, StringComparison.Ordinal))
        {
            return true;
        }

        if (tc.ExpectedTop1 is not null &&
            string.Equals(replacement, tc.ExpectedTop1, StringComparison.Ordinal))
        {
            return true;
        }

        for (int i = 0; i < tc.AcceptableTop1Alternatives.Count; i++)
        {
            if (string.Equals(replacement, tc.AcceptableTop1Alternatives[i], StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static string FormatDiags(IReadOnlyList<Diagnostic> diagnostics)
    {
        if (diagnostics.Count == 0)
            return "[NONE]";

        return string.Join(" ; ", diagnostics.Select(static d =>
            $"[{d.RuleId} '{d.OriginalText}' -> {string.Join(", ", d.Fixes.Select(static f => string.Join(string.Empty, f.Edits.Select(static e => e.ReplacementText))))}]"));
    }
}
