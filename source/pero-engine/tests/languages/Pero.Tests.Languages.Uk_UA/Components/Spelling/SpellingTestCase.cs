namespace Pero.Tests.Languages.Uk_UA.Components.Spelling;

public sealed class SpellingTestCase
{
    public string Name { get; set; } = string.Empty;
    public string Input { get; set; } = string.Empty;
    public string Expected { get; set; } = string.Empty;
    public string? Category { get; set; }

    public string ResolveCategory()
    {
        if (!string.IsNullOrWhiteSpace(Category))
            return Category!;

        int pipeIndex = Name.IndexOf('|');
        return pipeIndex > 0 ? Name[..pipeIndex].Trim() : "General";
    }

    public override string ToString() => $"{Name}: {Input} -> {Expected}";
}
