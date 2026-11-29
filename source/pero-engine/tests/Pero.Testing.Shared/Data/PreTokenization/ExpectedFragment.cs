namespace Pero.Testing.Shared.Data.PreTokenization;

public sealed class ExpectedFragment
{
    public string Kind { get; set; } = string.Empty;
    public string EntityKind { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public int Start { get; set; }
    public int Length { get; set; }
}
