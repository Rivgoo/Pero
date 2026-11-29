using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Data.Golden;

namespace Pero.Testing.Shared.Harnesses;

/// <summary>
/// End-to-end golden harness executing <see cref="IPeroEngine.Analyze"/> and asserting
/// coordinate soundness, non-overlapping arbitration, expected fixes, and fix convergence.
/// </summary>
public abstract class EngineGoldenTestBase
{
    protected EngineGoldenTestBase(IPeroEngine engine, LanguageCode language)
    {
        ArgumentNullException.ThrowIfNull(engine);
        Engine = engine;
        Language = language;
    }

    protected IPeroEngine Engine { get; }
    protected LanguageCode Language { get; }

    protected void AssertGolden(string? targetRuleId, GoldenTestCase testCase, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(testCase);

        AnalysisProfile profile = BuildProfile(testCase);
        AnalysisReport report = Engine.Analyze(new AnalysisCommand(testCase.Text, Language, profile)).AssertSuccess();

        RuleId? targetFilter = string.IsNullOrWhiteSpace(targetRuleId) ? null : new RuleId(targetRuleId);
        var options = new DiagnosticVerificationOptions { TargetRuleFilter = targetFilter };
        string contextLabel = string.IsNullOrWhiteSpace(fileName) ? testCase.Name : $"{fileName} | {testCase.Name}";

        DiagnosticVerifier.Verify(testCase.Text, report.Diagnostics, testCase.Diagnostics, options, contextLabel);

        VerifySingleDiagnosticFixConvergence(testCase, report.Diagnostics, profile, targetFilter, contextLabel);
    }

    private void VerifySingleDiagnosticFixConvergence(
        GoldenTestCase testCase,
        IReadOnlyList<Diagnostic> diagnostics,
        AnalysisProfile profile,
        RuleId? targetFilter,
        string contextLabel)
    {
        if (testCase.Diagnostics.Count != 1 || !testCase.Diagnostics[0].VerifyConvergence)
            return;

        List<Diagnostic> matching = targetFilter.HasValue
            ? diagnostics.Where(d => d.RuleId == targetFilter.Value).ToList()
            : [.. diagnostics];

        if (matching.Count != 1 || matching[0].Fixes.Count == 0)
            return;

        Diagnostic targetDiag = matching[0];
        SuggestedFix topFix = targetDiag.Fixes[0];
        string fixedText = DiagnosticVerifier.ApplyFix(testCase.Text, topFix);

        AnalysisReport recheck = Engine.Analyze(new AnalysisCommand(fixedText, Language, profile)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(fixedText, recheck.Diagnostics);

        int editStart = topFix.Edits.Min(static e => e.Span.Start);
        int rawSpanEnd = topFix.Edits.Max(static e => e.Span.End);
        int netDelta = topFix.Edits.Sum(static e => e.ReplacementText.Length - e.Span.Length);
        int fixedRegionEnd = Math.Max(editStart, rawSpanEnd + netDelta);

        bool stillFires = recheck.Diagnostics.Any(d =>
            d.RuleId == targetDiag.RuleId &&
            d.Span.Start < Math.Max(fixedRegionEnd, editStart + 1) &&
            d.Span.End > editStart);

        stillFires.Should().BeFalse(
            $"{contextLabel}: applying top fix for [{targetDiag.RuleId}] caused the same rule to re-fire in '{fixedText}'.");
    }

    private static AnalysisProfile BuildProfile(GoldenTestCase testCase)
    {
        HashSet<RuleId>? disabled = null;
        if (testCase.DisabledRules is { Count: > 0 })
        {
            disabled = new HashSet<RuleId>(testCase.DisabledRules.Count);
            foreach (string id in testCase.DisabledRules)
                disabled.Add(new RuleId(id));
        }

        HashSet<string>? ignored = testCase.IgnoredWords is { Count: > 0 }
            ? new HashSet<string>(testCase.IgnoredWords, StringComparer.OrdinalIgnoreCase)
            : null;

        if (disabled is null && testCase.LanguageOptions is null && ignored is null)
            return AnalysisProfile.Default;

        return new AnalysisProfile(
            disabledRules: disabled,
            sessionIgnoredWords: ignored,
            languageOptions: testCase.LanguageOptions);
    }
}
