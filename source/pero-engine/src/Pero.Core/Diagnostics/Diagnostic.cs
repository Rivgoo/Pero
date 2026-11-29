using Pero.Core.Common.Guards;
using Pero.Core.Identity;
using Pero.Core.Text;

namespace Pero.Core.Diagnostics;

/// <summary>
/// Immutable linguistic finding emitted by an analyzer or spell-checker.
/// Coordinates are normalized during intermediate stages and projected to exact raw offsets by the arbiter.
/// </summary>
public sealed record Diagnostic
{
    public Diagnostic(
        RuleId ruleId,
        DiagnosticCategory category,
        DiagnosticSeverity severity,
        TextSpan span,
        string originalText,
        IReadOnlyList<SuggestedFix> fixes,
        IReadOnlyDictionary<string, string>? messageArgs = null,
        float confidence = 1.0f,
        string? sourceAnalyzer = null)
    {
        Guard.DefinedEnum(category);
        Guard.DefinedEnum(severity);
        ArgumentNullException.ThrowIfNull(originalText);
        ArgumentNullException.ThrowIfNull(fixes);
        Guard.NonNegative(confidence);

        RuleId = ruleId;
        Category = category;
        Severity = severity;
        Span = span;
        OriginalText = originalText;
        Fixes = fixes;
        MessageArgs = messageArgs;
        Confidence = confidence;
        SourceAnalyzer = sourceAnalyzer;
    }

    public RuleId RuleId { get; }
    public DiagnosticCategory Category { get; }
    public DiagnosticSeverity Severity { get; }
    public TextSpan Span { get; }
    public string OriginalText { get; }
    public IReadOnlyList<SuggestedFix> Fixes { get; }
    public IReadOnlyDictionary<string, string>? MessageArgs { get; }
    public float Confidence { get; }
    public string? SourceAnalyzer { get; }
}
