using Pero.Core.Diagnostics;

namespace Pero.Testing.Shared.Data.Golden;

public sealed class ExpectedDiagnostic
{
    public string? RuleId { get; set; }
    public DiagnosticCategory? Category { get; set; }
    public DiagnosticSeverity? Severity { get; set; }
    public string Original { get; set; } = string.Empty;
    public int Start { get; set; }
    public int Length { get; set; }
    public List<ExpectedFix>? Fixes { get; init; }
    public bool ExactFixes { get; set; }
    public Dictionary<string, string>? Args { get; init; }
    public string? ExpectedTextAfterTopFix { get; set; }
    public bool VerifyConvergence { get; set; } = true;
}
