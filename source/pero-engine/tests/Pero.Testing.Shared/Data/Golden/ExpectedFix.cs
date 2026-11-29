using Pero.Core.Diagnostics;

namespace Pero.Testing.Shared.Data.Golden;

public sealed class ExpectedFix
{
    public FixKind? Kind { get; set; }
    public string? ReplacementText { get; set; }
    public string? DisplayLabelKey { get; set; }
    public int? EditStart { get; set; }
    public int? EditLength { get; set; }
    public int? MaxRank { get; set; }
}
