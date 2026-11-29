namespace Pero.Testing.Shared.Data.Golden;

public sealed class GoldenTestSuite
{
    public string? RuleId { get; set; }
    public string Description { get; set; } = string.Empty;
    public List<GoldenTestCase> Cases { get; init; } = [];
}
