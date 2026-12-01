using Pero.Engine.Incremental;
using Pero.Engine.PreTokenization;
using Pero.Engine.Structure;

namespace Pero.Tests.Engine.Incremental;

public sealed class StructuralChunkPartitionerTests
{
    private static readonly StructuralBreakOptions _defaultOptions = new(
        new HashSet<string>(StringComparer.Ordinal) { ".", "!", "?", "…", "?!", "!?" },
        new HashSet<string>(StringComparer.Ordinal) { "»", "\"", "“", "”", ")", "]" });

    [Fact]
    public void Partition_EmptyAndSingleParagraphInputs_ReturnExpectedDescriptors()
    {
        StructuralChunkPartitioner.Partition(string.Empty, _defaultOptions, null).Should().BeEmpty();

        const string softWrappedSingle = "Перше речення. Друге речення,\nм'яке перенесення.";
        List<StructuralChunkDescriptor> chunks = StructuralChunkPartitioner.Partition(softWrappedSingle, _defaultOptions, null);

        chunks.Should().ContainSingle();
        chunks[0].RawStart.Should().Be(0);
        chunks[0].RawLength.Should().Be(softWrappedSingle.Length);

        const string hardBrokenTwoParagraphs = "Перше речення. Друге речення.\nНовий абзац після крапки.";
        List<StructuralChunkDescriptor> splitChunks = StructuralChunkPartitioner.Partition(hardBrokenTwoParagraphs, _defaultOptions, null);
        splitChunks.Should().HaveCount(2);
    }

    [Fact]
    public void Partition_SplitsOnBlankLinesTerminatorsColonsAndListMarkers_PreservingExactSlices()
    {
        const string doc =
            "План:\n" +
            "- Перший\n" +
            "- Другий\r\n" +
            "1. Третій.\n\n" +
            "Останній абзац.";

        List<StructuralChunkDescriptor> chunks = StructuralChunkPartitioner.Partition(doc, _defaultOptions, null);

        string[] slices = chunks.Select(c => doc.Substring(c.RawStart, c.RawLength)).ToArray();
        slices.Should().Equal(
            "План:\n",
            "- Перший\n",
            "- Другий\r\n",
            "1. Третій.\n",
            "\nОстанній абзац.");
    }

    [Fact]
    public void Partition_SuppressesBlankLineSplitsInsideMultiLineProtectedCodeBlocks()
    {
        var preTokenizer = new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault());
        const string htmlDoc =
            "Проза зверху.\n\n" +
            "<div>\n" +
            "<p>Рядок один</p>\n\n" +
            "<p>Рядок два</p>\n" +
            "</div>\n\n" +
            "Проза знизу.";

        List<StructuralChunkDescriptor> chunks = StructuralChunkPartitioner.Partition(htmlDoc, _defaultOptions, preTokenizer);

        string[] slices = chunks.Select(c => htmlDoc.Substring(c.RawStart, c.RawLength)).ToArray();
        slices.Should().HaveCount(3);
        slices[0].Should().Be("Проза зверху.\n");
        slices[1].Should().Contain("<div>").And.Contain("</div>");
        slices[2].Should().Be("\nПроза знизу.");
    }
}
