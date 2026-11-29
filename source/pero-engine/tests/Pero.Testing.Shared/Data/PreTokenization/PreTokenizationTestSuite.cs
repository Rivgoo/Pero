namespace Pero.Testing.Shared.Data.PreTokenization;

public sealed class PreTokenizationTestSuite
{
    public string Description { get; set; } = string.Empty;
    public List<PreTokenizationTestCase> Cases { get; init; } = [];
}
