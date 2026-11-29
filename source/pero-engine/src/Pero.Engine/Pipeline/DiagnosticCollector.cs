using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Engine.Pipeline;

/// <summary>
/// Thread-confined per-request diagnostic sink enforcing active <see cref="AnalysisProfile"/> filters
/// and recording pre-spelling span claims before spell-check execution.
/// </summary>
internal sealed class DiagnosticCollector : IDiagnosticCollector
{
    private readonly AnalysisProfile _profile;
    private readonly IReadOnlyDictionary<RuleId, RuleDescriptor> _ruleCatalog;
    private readonly CancellationToken _cancellationToken;
    private readonly List<Diagnostic> _rawDiagnostics = [];
    private readonly List<TextSpan> _claimedSpans = [];

    public DiagnosticCollector(
        AnalysisProfile profile,
        IReadOnlyDictionary<RuleId, RuleDescriptor> ruleCatalog,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(ruleCatalog);

        _profile = profile;
        _ruleCatalog = ruleCatalog;
        _cancellationToken = cancellationToken;
    }

    public IReadOnlyList<Diagnostic> RawDiagnostics => _rawDiagnostics;

    public bool IsRuleEnabled(RuleId ruleId) =>
        _ruleCatalog.TryGetValue(ruleId, out RuleDescriptor? descriptor)
            ? _profile.IsRuleEnabled(descriptor)
            : _profile.IsRuleEnabled(ruleId, DiagnosticCategory.None);

    public void Report(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        _cancellationToken.ThrowIfCancellationRequested();

        if (!IsRuleEnabled(diagnostic.RuleId))
            return;

        _rawDiagnostics.Add(diagnostic);
    }

    public void ClaimSpan(TextSpan normalizedSpan)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        _claimedSpans.Add(normalizedSpan);
    }

    public bool IsSpanClaimed(TextSpan normalizedSpan)
    {
        for (int i = 0; i < _claimedSpans.Count; i++)
        {
            TextSpan claimed = _claimedSpans[i];
            if (claimed.OverlapsWith(normalizedSpan))
                return true;

            if (normalizedSpan.IsEmpty && claimed.Start <= normalizedSpan.Start && normalizedSpan.Start < claimed.End)
                return true;
        }

        return false;
    }

    public ArtifactClaimLayer CreateClaimLayerSnapshot() => new([.. _claimedSpans]);
}
