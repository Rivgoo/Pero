using System.Diagnostics;
using Pero.Core.Document;
using Pero.Engine.PreTokenization.Detectors;

namespace Pero.Tests.Engine.PreTokenization;

public sealed class SafeCodeBlockDetectorTests
{
    private readonly SafeCodeBlockDetector _detector = new();

    [Fact]
    public void Detect_AdversarialUnclosedBracesHtmlAndSqlPayloads_CompletesWithoutReDoS()
    {
        string fiftyThousandBraces = "if (x) " + new string('{', 50_000);
        string fiftyThousandTags = string.Concat(Enumerable.Repeat("<div>", 10_000));
        string fiftyThousandSelects = string.Concat(Enumerable.Repeat("SELECT something ", 5_000));

        var results = new List<TextFragment>();
        var sw = Stopwatch.StartNew();

        _detector.Detect(fiftyThousandBraces.AsSpan(), results);
        _detector.Detect(fiftyThousandTags.AsSpan(), results);
        _detector.Detect(fiftyThousandSelects.AsSpan(), results);

        sw.Stop();
        sw.ElapsedMilliseconds.Should().BeLessThan(250, "ReDoS-immune linear scanning must process adversarial payloads quickly");
    }

    [Fact]
    public void Detect_BracesInsideQuotedStringsAndSelfClosingTags_AreHandledAccurately()
    {
        const string input = "Код: if (ok) { string s = \"} not closing\"; } та <input type=\"text\" /> готово.";
        var matches = new List<TextFragment>();

        _detector.Detect(input.AsSpan(), matches);

        matches.Should().HaveCount(2);
        matches[0].Text.Should().Be("if (ok) { string s = \"} not closing\"; }");
        matches[1].Text.Should().Be("<input type=\"text\" />");
    }

    [Fact]
    public void Detect_LowercaseSqlVerbsInProse_NeverTriggerCodeDetection()
    {
        const string prose = "Please select one item; update the title; delete duplicates; drop old cache.";
        var matches = new List<TextFragment>();

        _detector.Detect(prose.AsSpan(), matches);

        matches.Should().BeEmpty();
    }
}
