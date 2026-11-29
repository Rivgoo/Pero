namespace Pero.Testing.Shared.Data.Golden;

public sealed class GoldenTestCase
{
    public string Name { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public List<ExpectedDiagnostic> Diagnostics { get; init; } = [];
    public List<string>? DisabledRules { get; init; }
    public Dictionary<string, string>? LanguageOptions { get; init; }
    public List<string>? IgnoredWords { get; init; }
}
