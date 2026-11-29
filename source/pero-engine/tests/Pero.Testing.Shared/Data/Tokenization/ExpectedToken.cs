namespace Pero.Testing.Shared.Data.Tokenization;

public sealed class ExpectedToken
{
    public string Text { get; set; } = string.Empty;
    public string NormalizedText { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string? EntityKind { get; set; }
    public List<string>? RequiredTraits { get; init; }
    public List<string>? ForbiddenTraits { get; init; }
    public int Start { get; set; }
    public int Length { get; set; }
}
