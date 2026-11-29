namespace Pero.Engine.Arbitration;

public sealed class DiagnosticArbitrationOptions
{
    public bool DropNoOpFixes { get; init; } = true;
    public bool DropDiagnosticsWhoseFixesAreAllNoOps { get; init; } = true;
    public int FallbackUnregisteredRulePriority { get; init; }
}
