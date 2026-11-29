namespace Pero.Testing.Shared.Data.Segmentation;

public sealed class SegmentationTestCase
{
    public string Name { get; set; } = string.Empty;
    public string Input { get; set; } = string.Empty;
    public List<string> ExpectedSentences { get; init; } = [];
    public List<List<string>>? ExpectedParagraphs { get; init; }
}
