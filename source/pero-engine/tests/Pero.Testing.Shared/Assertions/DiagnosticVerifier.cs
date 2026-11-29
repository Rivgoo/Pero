using FluentAssertions.Execution;
using Pero.Core.Diagnostics;
using Pero.Core.Identity;
using Pero.Testing.Shared.Data.Golden;

namespace Pero.Testing.Shared.Assertions;

public sealed class DiagnosticVerificationOptions
{
    public RuleId? TargetRuleFilter { get; init; }
    public bool EnforceNonVacuousFixes { get; init; } = true;
}

/// <summary>
/// Enforces universal engine invariants (raw-offset anchoring, conflict-freedom, non-vacuous fixes)
/// and validates expected diagnostics, structured fixes, message arguments, and fix application outcomes.
/// </summary>
public static class DiagnosticVerifier
{
    public static void VerifyUniversalInvariants(
        string rawInput,
        IReadOnlyList<Diagnostic> diagnostics,
        bool enforceNonVacuousFixes = true)
    {
        ArgumentNullException.ThrowIfNull(rawInput);
        ArgumentNullException.ThrowIfNull(diagnostics);

        using var scope = new AssertionScope();

        for (int i = 0; i < diagnostics.Count; i++)
        {
            Diagnostic current = diagnostics[i];
            current.Span.Start.Should().BeGreaterThanOrEqualTo(0);
            current.Span.End.Should().BeLessThanOrEqualTo(
                rawInput.Length,
                $"diagnostic [{current.RuleId}] span {current.Span} exceeds raw text length {rawInput.Length}");

            if (current.Span.End <= rawInput.Length)
            {
                string rawSlice = rawInput.Substring(current.Span.Start, current.Span.Length);
                current.OriginalText.Should().Be(
                    rawSlice,
                    $"diagnostic [{current.RuleId}] OriginalText drifted from raw text at {current.Span}");
            }

            if (i > 0)
            {
                Diagnostic prev = diagnostics[i - 1];
                current.Span.Start.Should().BeGreaterThanOrEqualTo(
                    prev.Span.End,
                    $"arbiter invariant violated: [{prev.RuleId}] {prev.Span} overlaps [{current.RuleId}] {current.Span}");
            }

            for (int f = 0; f < current.Fixes.Count; f++)
            {
                SuggestedFix fix = current.Fixes[f];
                fix.Edits.Should().NotBeEmpty();

                foreach (TextEdit edit in fix.Edits)
                {
                    edit.Span.Start.Should().BeGreaterThanOrEqualTo(0);
                    edit.Span.End.Should().BeLessThanOrEqualTo(
                        rawInput.Length,
                        $"edit span {edit.Span} in [{current.RuleId}] exceeds raw text length {rawInput.Length}");
                }

                if (enforceNonVacuousFixes)
                {
                    string afterApply = ApplyFix(rawInput, fix);
                    afterApply.Should().NotBe(
                        rawInput,
                        $"no-op fix detected in [{current.RuleId}] at {current.Span}");
                }
            }
        }
    }

    public static void Verify(
        string rawInput,
        IReadOnlyList<Diagnostic> allActualDiagnostics,
        IReadOnlyList<ExpectedDiagnostic> expectedDiagnostics,
        DiagnosticVerificationOptions? options = null,
        string? contextLabel = null)
    {
        ArgumentNullException.ThrowIfNull(rawInput);
        ArgumentNullException.ThrowIfNull(allActualDiagnostics);
        ArgumentNullException.ThrowIfNull(expectedDiagnostics);

        DiagnosticVerificationOptions effectiveOptions = options ?? new DiagnosticVerificationOptions();
        VerifyUniversalInvariants(rawInput, allActualDiagnostics, effectiveOptions.EnforceNonVacuousFixes);

        List<Diagnostic> scopedActual = effectiveOptions.TargetRuleFilter.HasValue
            ? allActualDiagnostics.Where(d => d.RuleId == effectiveOptions.TargetRuleFilter.Value).ToList()
            : [.. allActualDiagnostics];

        scopedActual.Sort(static (a, b) => a.Span.Start.CompareTo(b.Span.Start));
        List<ExpectedDiagnostic> sortedExpected = expectedDiagnostics.OrderBy(static e => e.Start).ToList();

        string prefix = string.IsNullOrWhiteSpace(contextLabel) ? string.Empty : $"{contextLabel}: ";
        string foundSummary = string.Join(", ", scopedActual.Select(static d => $"[{d.RuleId}] {d.Span} '{d.OriginalText}'"));

        using var scope = new AssertionScope();

        scopedActual.Should().HaveSameCount(
            sortedExpected,
            $"{prefix}Input '{rawInput}' expected {sortedExpected.Count} diagnostics but found {scopedActual.Count}.\nFound: {foundSummary}");

        int pairCount = Math.Min(scopedActual.Count, sortedExpected.Count);
        for (int i = 0; i < pairCount; i++)
            VerifySingleDiagnostic(rawInput, scopedActual[i], sortedExpected[i], prefix, i);
    }

    public static string ApplyFix(string rawInput, SuggestedFix fix)
    {
        ArgumentNullException.ThrowIfNull(rawInput);
        ArgumentNullException.ThrowIfNull(fix);

        List<TextEdit> descendingEdits = fix.Edits
            .OrderByDescending(static e => e.Span.Start)
            .ThenByDescending(static e => e.Span.End)
            .ToList();

        string current = rawInput;
        int prevEditStart = int.MaxValue;

        foreach (TextEdit edit in descendingEdits)
        {
            if (edit.Span.End > prevEditStart)
                throw new InvalidOperationException($"SuggestedFix contains overlapping edits around {edit.Span}.");

            current = string.Concat(
                current.AsSpan(0, edit.Span.Start),
                edit.ReplacementText,
                current.AsSpan(edit.Span.End));

            prevEditStart = edit.Span.Start;
        }

        return current;
    }

    private static void VerifySingleDiagnostic(
        string rawInput,
        Diagnostic actual,
        ExpectedDiagnostic expected,
        string prefix,
        int index)
    {
        if (!string.IsNullOrWhiteSpace(expected.RuleId))
            actual.RuleId.Value.Should().Be(expected.RuleId, $"{prefix}Diagnostic[{index}] RuleId mismatch.");

        if (expected.Category.HasValue)
            actual.Category.Should().Be(expected.Category.Value, $"{prefix}Diagnostic[{index}] Category mismatch.");

        if (expected.Severity.HasValue)
            actual.Severity.Should().Be(expected.Severity.Value, $"{prefix}Diagnostic[{index}] Severity mismatch.");

        actual.OriginalText.Should().Be(expected.Original, $"{prefix}Diagnostic[{index}] OriginalText mismatch.");
        actual.Span.Start.Should().Be(expected.Start, $"{prefix}Diagnostic[{index}] Span.Start mismatch.");
        actual.Span.Length.Should().Be(expected.Length, $"{prefix}Diagnostic[{index}] Span.Length mismatch.");

        if (expected.Args is not null && expected.Args.Count > 0)
        {
            actual.MessageArgs.Should().NotBeNull($"{prefix}Diagnostic[{index}] expected MessageArgs.");
            actual.MessageArgs!.Should().Contain(expected.Args);
        }

        if (expected.Fixes is not null)
            VerifyFixes(actual, expected, prefix, index);

        if (expected.ExpectedTextAfterTopFix is not null)
        {
            actual.Fixes.Should().NotBeEmpty($"{prefix}Diagnostic[{index}] must emit at least one fix to verify ExpectedTextAfterTopFix.");
            if (actual.Fixes.Count > 0)
            {
                string fixedText = ApplyFix(rawInput, actual.Fixes[0]);
                fixedText.Should().Be(expected.ExpectedTextAfterTopFix, $"{prefix}Diagnostic[{index}] top fix output mismatch.");
            }
        }
    }

    private static void VerifyFixes(
        Diagnostic actual,
        ExpectedDiagnostic expected,
        string prefix,
        int index)
    {
        if (expected.Fixes!.Count == 0)
        {
            actual.Fixes.Should().BeEmpty($"{prefix}Diagnostic[{index}] expected no fixes.");
            return;
        }

        if (expected.ExactFixes)
        {
            actual.Fixes.Should().HaveSameCount(expected.Fixes, $"{prefix}Diagnostic[{index}] exact fix count mismatch.");
            int count = Math.Min(actual.Fixes.Count, expected.Fixes.Count);
            for (int f = 0; f < count; f++)
                MatchesExpectedFix(actual.Fixes[f], expected.Fixes[f]).Should().BeTrue(
                    $"{prefix}Diagnostic[{index}] fix[{f}] did not match expected specification.");
            return;
        }

        foreach (ExpectedFix expectedFix in expected.Fixes)
        {
            int matchedIdx = -1;
            for (int f = 0; f < actual.Fixes.Count; f++)
            {
                if (MatchesExpectedFix(actual.Fixes[f], expectedFix))
                {
                    matchedIdx = f;
                    break;
                }
            }

            string actualFixSummary = string.Join(
                ", ",
                actual.Fixes.Select(static f => $"{f.Kind}:'{string.Join("|", f.Edits.Select(static e => e.ReplacementText))}'"));

            matchedIdx.Should().BeGreaterThanOrEqualTo(
                0,
                $"{prefix}Diagnostic[{index}] missing expected fix ({expectedFix.Kind}: '{expectedFix.ReplacementText}'). Actual: [{actualFixSummary}]");

            if (expectedFix.MaxRank.HasValue && matchedIdx >= 0)
            {
                matchedIdx.Should().BeLessThanOrEqualTo(
                    expectedFix.MaxRank.Value,
                    $"{prefix}Diagnostic[{index}] fix '{expectedFix.ReplacementText}' ranked at index {matchedIdx}, expected <= {expectedFix.MaxRank.Value}.");
            }
        }
    }

    private static bool MatchesExpectedFix(SuggestedFix actual, ExpectedFix expected)
    {
        if (expected.Kind.HasValue && actual.Kind != expected.Kind.Value)
            return false;

        if (expected.DisplayLabelKey is not null &&
            !string.Equals(actual.DisplayLabelKey, expected.DisplayLabelKey, StringComparison.Ordinal))
        {
            return false;
        }

        if (expected.ReplacementText is not null)
        {
            string combinedReplacement = string.Join(string.Empty, actual.Edits.Select(static e => e.ReplacementText));
            if (!string.Equals(combinedReplacement, expected.ReplacementText, StringComparison.Ordinal))
                return false;
        }

        if (expected.EditStart.HasValue)
        {
            if (actual.Edits.Count == 0 || actual.Edits[0].Span.Start != expected.EditStart.Value)
                return false;
        }

        if (expected.EditLength.HasValue)
        {
            if (actual.Edits.Count == 0 || actual.Edits[0].Span.Length != expected.EditLength.Value)
                return false;
        }

        return true;
    }
}
