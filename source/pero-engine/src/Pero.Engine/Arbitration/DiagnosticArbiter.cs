using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Engine.Arbitration;

/// <summary>
/// Projects normalized diagnostics and fixes onto exact raw <see cref="SourceText"/> offsets,
/// eliminates no-op self-flagging suggestions, resolves duplicate diagnostics, and performs
/// deterministic O(M log M) sweep-line conflict arbitration.
/// </summary>
public sealed class DiagnosticArbiter : IDiagnosticArbiter
{
    private readonly DiagnosticArbitrationOptions _options;

    public DiagnosticArbiter(DiagnosticArbitrationOptions? options = null) =>
        _options = options ?? new DiagnosticArbitrationOptions();

    public ArbitrationOutcome Resolve(
        AnalyzedDocument document,
        IReadOnlyList<Diagnostic> rawDiagnostics,
        IReadOnlyDictionary<RuleId, RuleDescriptor> ruleCatalog,
        AnalysisProfile profile,
        bool captureSuppressed,
        Action<EngineWarning>? onWarning = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(rawDiagnostics);
        ArgumentNullException.ThrowIfNull(ruleCatalog);
        ArgumentNullException.ThrowIfNull(profile);

        if (rawDiagnostics.Count == 0)
            return new ArbitrationOutcome([], []);

        var deduplicated = new Dictionary<(TextSpan Span, RuleId RuleId), ProjectedCandidate>(rawDiagnostics.Count);

        for (int i = 0; i < rawDiagnostics.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ProjectedCandidate? projected = ProjectAndFilterDiagnostic(
                rawDiagnostics[i],
                document,
                ruleCatalog,
                profile,
                onWarning);

            if (projected is null)
                continue;

            var key = (projected.Diagnostic.Span, projected.Diagnostic.RuleId);
            if (!deduplicated.TryGetValue(key, out ProjectedCandidate? existing) ||
                projected.Diagnostic.Confidence > existing.Diagnostic.Confidence)
            {
                deduplicated[key] = projected;
            }
        }

        if (deduplicated.Count == 0)
            return new ArbitrationOutcome([], []);

        var orderedByPriority = new List<ProjectedCandidate>(deduplicated.Values);
        orderedByPriority.Sort(static (a, b) => CompareByPriority(a, b));

        var acceptedNonEmpty = new List<(TextSpan Span, RuleId RuleId)>(orderedByPriority.Count);
        var acceptedEmptyPositions = new Dictionary<int, RuleId>();
        var accepted = new List<Diagnostic>(orderedByPriority.Count);
        List<SuppressedDiagnostic>? suppressed = captureSuppressed ? [] : null;

        for (int i = 0; i < orderedByPriority.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ProjectedCandidate candidate = orderedByPriority[i];
            if (TryFindConflict(candidate.Diagnostic.Span, acceptedNonEmpty, acceptedEmptyPositions, out RuleId winnerRuleId))
            {
                suppressed?.Add(new SuppressedDiagnostic(candidate.Diagnostic, winnerRuleId));
                continue;
            }

            AcceptInterval(candidate.Diagnostic.Span, candidate.Diagnostic.RuleId, acceptedNonEmpty, acceptedEmptyPositions);
            accepted.Add(candidate.Diagnostic);
        }

        accepted.Sort(static (a, b) => CompareByPosition(a, b));

        return new ArbitrationOutcome(
            accepted,
            suppressed is not null ? suppressed : []);
    }

    private ProjectedCandidate? ProjectAndFilterDiagnostic(
        Diagnostic raw,
        AnalyzedDocument document,
        IReadOnlyDictionary<RuleId, RuleDescriptor> ruleCatalog,
        AnalysisProfile profile,
        Action<EngineWarning>? onWarning)
    {
        if (!ruleCatalog.TryGetValue(raw.RuleId, out RuleDescriptor? descriptor))
        {
            onWarning?.Invoke(new EngineWarning(
                "Arbiter.UnregisteredRule",
                $"Diagnostic emitted for unregistered rule '{raw.RuleId}'.",
                nameof(DiagnosticArbiter)));
        }

        bool isEnabled = descriptor is not null
            ? profile.IsRuleEnabled(descriptor)
            : profile.IsRuleEnabled(raw.RuleId, raw.Category);

        if (!isEnabled)
            return null;

        TextSpan rawSpan = document.SourceMap.MapToRaw(raw.Span);
        string rawOriginal = document.SourceText.Slice(rawSpan);

        IReadOnlyList<SuggestedFix> projectedFixes = ProjectFixes(
            raw.Fixes,
            document,
            profile.MaxSuggestionsPerDiagnostic);

        if (_options.DropDiagnosticsWhoseFixesAreAllNoOps &&
            raw.Fixes.Count > 0 &&
            projectedFixes.Count == 0)
        {
            onWarning?.Invoke(new EngineWarning(
                "Arbiter.NoOpDiagnosticDropped",
                $"Dropped diagnostic '{raw.RuleId}' at {rawSpan} because all suggested fixes produced identical raw text.",
                nameof(DiagnosticArbiter)));
            return null;
        }

        DiagnosticSeverity effectiveSeverity = descriptor is not null
            ? profile.ResolveSeverity(descriptor)
            : raw.Severity;

        DiagnosticCategory effectiveCategory = descriptor?.Category ?? raw.Category;
        int priority = descriptor?.ArbitrationPriority ?? _options.FallbackUnregisteredRulePriority;

        var projectedDiagnostic = new Diagnostic(
            raw.RuleId,
            effectiveCategory,
            effectiveSeverity,
            rawSpan,
            rawOriginal,
            projectedFixes,
            raw.MessageArgs,
            raw.Confidence,
            raw.SourceAnalyzer);

        return new ProjectedCandidate(projectedDiagnostic, priority);
    }

    private IReadOnlyList<SuggestedFix> ProjectFixes(
        IReadOnlyList<SuggestedFix> rawFixes,
        AnalyzedDocument document,
        int maxSuggestions)
    {
        if (rawFixes.Count == 0)
            return [];

        var validFixes = new List<SuggestedFix>(Math.Min(rawFixes.Count, maxSuggestions));

        for (int i = 0; i < rawFixes.Count && validFixes.Count < maxSuggestions; i++)
        {
            SuggestedFix rawFix = rawFixes[i];
            var projectedEdits = new TextEdit[rawFix.Edits.Count];

            for (int e = 0; e < rawFix.Edits.Count; e++)
            {
                TextEdit rawEdit = rawFix.Edits[e];
                TextSpan mappedEditSpan = document.SourceMap.MapToRaw(rawEdit.Span);
                projectedEdits[e] = new TextEdit(mappedEditSpan, rawEdit.ReplacementText);
            }

            if (_options.DropNoOpFixes && IsNoOpFix(document.SourceText, projectedEdits))
                continue;

            validFixes.Add(new SuggestedFix(
                rawFix.Kind,
                projectedEdits,
                rawFix.Confidence,
                rawFix.DisplayLabelKey));
        }

        return validFixes;
    }

    private static bool IsNoOpFix(SourceText sourceText, TextEdit[] edits)
    {
        for (int i = 0; i < edits.Length; i++)
        {
            TextEdit edit = edits[i];
            if (!sourceText.AsSpan(edit.Span).SequenceEqual(edit.ReplacementText.AsSpan()))
                return false;
        }

        return true;
    }

    private static bool TryFindConflict(
        TextSpan candidateSpan,
        List<(TextSpan Span, RuleId RuleId)> acceptedNonEmpty,
        Dictionary<int, RuleId> acceptedEmptyPositions,
        out RuleId winningRuleId)
    {
        if (candidateSpan.IsEmpty)
        {
            if (acceptedEmptyPositions.TryGetValue(candidateSpan.Start, out winningRuleId))
                return true;

            int upper = UpperBoundByStart(acceptedNonEmpty, candidateSpan.Start + 1);
            int prevIdx = upper - 1;
            if (prevIdx >= 0 && candidateSpan.Start < acceptedNonEmpty[prevIdx].Span.End)
            {
                winningRuleId = acceptedNonEmpty[prevIdx].RuleId;
                return true;
            }

            winningRuleId = default;
            return false;
        }

        int idx = UpperBoundByStart(acceptedNonEmpty, candidateSpan.End);
        if (idx > 0 && acceptedNonEmpty[idx - 1].Span.End > candidateSpan.Start)
        {
            winningRuleId = acceptedNonEmpty[idx - 1].RuleId;
            return true;
        }

        if (acceptedEmptyPositions.Count > 0)
        {
            foreach ((int emptyPos, RuleId emptyRuleId) in acceptedEmptyPositions)
            {
                if (emptyPos >= candidateSpan.Start && emptyPos < candidateSpan.End)
                {
                    winningRuleId = emptyRuleId;
                    return true;
                }
            }
        }

        winningRuleId = default;
        return false;
    }

    private static void AcceptInterval(
        TextSpan span,
        RuleId ruleId,
        List<(TextSpan Span, RuleId RuleId)> acceptedNonEmpty,
        Dictionary<int, RuleId> acceptedEmptyPositions)
    {
        if (span.IsEmpty)
        {
            acceptedEmptyPositions[span.Start] = ruleId;
            return;
        }

        int insertIndex = UpperBoundByStart(acceptedNonEmpty, span.End);
        acceptedNonEmpty.Insert(insertIndex, (span, ruleId));
    }

    private static int UpperBoundByStart(List<(TextSpan Span, RuleId RuleId)> intervals, int startThreshold)
    {
        int lo = 0;
        int hi = intervals.Count;

        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (intervals[mid].Span.Start < startThreshold)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo;
    }

    private static int CompareByPriority(ProjectedCandidate left, ProjectedCandidate right)
    {
        int priorityCmp = right.Priority.CompareTo(left.Priority);
        if (priorityCmp != 0)
            return priorityCmp;

        int confidenceCmp = right.Diagnostic.Confidence.CompareTo(left.Diagnostic.Confidence);
        if (confidenceCmp != 0)
            return confidenceCmp;

        int lengthCmp = right.Diagnostic.Span.Length.CompareTo(left.Diagnostic.Span.Length);
        if (lengthCmp != 0)
            return lengthCmp;

        int startCmp = left.Diagnostic.Span.Start.CompareTo(right.Diagnostic.Span.Start);
        if (startCmp != 0)
            return startCmp;

        return string.CompareOrdinal(left.Diagnostic.RuleId.Value, right.Diagnostic.RuleId.Value);
    }

    private static int CompareByPosition(Diagnostic left, Diagnostic right)
    {
        int startCmp = left.Span.Start.CompareTo(right.Span.Start);
        if (startCmp != 0)
            return startCmp;

        int endCmp = left.Span.End.CompareTo(right.Span.End);
        if (endCmp != 0)
            return endCmp;

        return string.CompareOrdinal(left.RuleId.Value, right.RuleId.Value);
    }

    private sealed record ProjectedCandidate(Diagnostic Diagnostic, int Priority);
}
