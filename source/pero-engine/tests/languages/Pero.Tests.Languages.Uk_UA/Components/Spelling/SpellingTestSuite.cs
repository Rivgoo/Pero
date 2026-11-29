namespace Pero.Tests.Languages.Uk_UA.Components.Spelling;

public sealed class SpellingTestSuite
{
    public string? Description { get; set; }
    public List<SpellingTestCase> Cases { get; init; } = [];
}
