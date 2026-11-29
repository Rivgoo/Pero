using Pero.Core.Diagnostics;
using Pero.Core.Identity;
using Pero.Core.Text;

namespace Pero.Core.Pipeline;

/// <summary>
/// Push-based diagnostic sink honoring active profile filters and pre-spelling span claims.
/// </summary>
public interface IDiagnosticCollector
{
    bool IsRuleEnabled(RuleId ruleId);

    void Report(Diagnostic diagnostic);

    void ClaimSpan(TextSpan normalizedSpan);

    bool IsSpanClaimed(TextSpan normalizedSpan);
}
