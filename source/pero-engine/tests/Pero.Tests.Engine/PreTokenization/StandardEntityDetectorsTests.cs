using Pero.Core.Document;
using Pero.Engine.PreTokenization.Detectors;

namespace Pero.Tests.Engine.PreTokenization;

public sealed class StandardEntityDetectorsTests
{
    [Fact]
    public void FilePathDetector_AcceptsBoundaryPrecededPaths_AndRejectsInlineWordSlashes()
    {
        var detector = new FilePathDetector();
        var matches = new List<TextFragment>();

        detector.Detect("Швидкість км/год або (C:\\logs\\app.log) і \"/etc/config\".".AsSpan(), matches);

        matches.Should().HaveCount(2);
        matches[0].EntityKind.Should().Be(EntityKind.FilePath);
        matches[0].Text.Should().Be(@"C:\logs\app.log");
        matches[1].Text.Should().Be("/etc/config");
    }

    [Fact]
    public void NumericEntityDetector_RejectsPhoneOrMentionAttachedToWordCharacters()
    {
        var preTokenizer = new Pero.Engine.PreTokenization.DetectorPipelinePreTokenizer(
            new Pero.Engine.PreTokenization.PreTokenizationOptions(NumericEntityDetector.CreateDefaultDetectors()));

        IReadOnlyList<TextFragment> fragments = preTokenizer.Scan("word@user або word123-45-67");

        fragments.Should().AllSatisfy(static f => f.Kind.Should().Be(FragmentKind.Prose));
    }

    [Fact]
    public void UrlDetector_RecognizesHttpAndHttpsAndSkipsPlainProse()
    {
        var detector = new UrlDetector();
        var matches = new List<TextFragment>();

        detector.Detect("Звичайний текст без посилань.".AsSpan(), matches);
        matches.Should().BeEmpty();

        detector.Detect("Див. http://pero.org/docs?q=1#top та HTTPS://TEST.UA/path.".AsSpan(), matches);
        matches.Should().HaveCount(2);
        matches[0].Text.Should().Be("http://pero.org/docs?q=1#top");
        matches[1].Text.Should().Be("HTTPS://TEST.UA/path");
    }
}
