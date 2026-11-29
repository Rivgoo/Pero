namespace Pero.Testing.Shared.Data.PreTokenization;

public sealed class PreTokenizationTestCase
{
    public string Name { get; set; } = string.Empty;
    public string Input { get; set; } = string.Empty;
    public List<ExpectedFragment> Expected { get; init; } = [];
}
