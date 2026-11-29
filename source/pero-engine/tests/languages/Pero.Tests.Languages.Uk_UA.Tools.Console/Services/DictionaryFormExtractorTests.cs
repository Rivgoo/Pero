using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services;

public sealed class DictionaryFormExtractorTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "pero-tests", Guid.NewGuid().ToString("N"));

    public DictionaryFormExtractorTests() => Directory.CreateDirectory(_tempRoot);

    [Fact]
    public void ExtractForms_NormalizesCaseAndApostrophesWithUkrainianCultureAndHeapFallback()
    {
        string dictPath = Path.Combine(_tempRoot, "vesum.txt");
        string longUpper = new('Ґ', 270);
        string longLower = new('ґ', 270);

        File.WriteAllText(
            dictPath,
            string.Join('\n',
                string.Empty,
                "   \t  ",
                "книга книга noun:v_naz:f:s",
                "  ҐУДЗИК ґудзик noun:v_naz:m:s",
                "ЄНОТ єнот noun",
                "ЇЖАК їжак noun",
                "ІНДИК індик noun",
                "М’ЯЧ м'яч noun",
                "ПʼЯТА п'ята noun",
                $"{longUpper} {longLower} noun"),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        HashSet<string> normalized = DictionaryFormExtractor.ExtractForms(
            dictPath,
            lowercaseEntries: true,
            normalizeApostrophes: true).AssertSuccess();

        normalized.Should().BeEquivalentTo(
            "книга",
            "ґудзик",
            "єнот",
            "їжак",
            "індик",
            "м'яч",
            "п'ята",
            longLower);

        HashSet<string> preserved = DictionaryFormExtractor.ExtractForms(
            dictPath,
            lowercaseEntries: false,
            normalizeApostrophes: false).AssertSuccess();

        preserved.Should().Contain("ҐУДЗИК");
        preserved.Should().Contain("М’ЯЧ");
        preserved.Should().Contain("ПʼЯТА");
        preserved.Should().Contain(longUpper);
    }

    [Fact]
    public void ExtractForms_ValidatesMissingPathBlankPathAndCancellationAcrossStride()
    {
        ((Action)(() => _ = DictionaryFormExtractor.ExtractForms("  ", true, true)))
            .Should().ThrowExactly<ArgumentException>();

        DictionaryFormExtractor.ExtractForms(Path.Combine(_tempRoot, "missing.txt"), true, true)
            .AssertFailure(ErrorType.ResourceUnavailable, "Resource.Missing");

        string largeDict = Path.Combine(_tempRoot, "large_vesum.txt");
        var sb = new StringBuilder();
        for (int i = 0; i < 16_500; i++)
            sb.AppendLine("слово слово noun");

        File.WriteAllText(largeDict, sb.ToString());

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Result<HashSet<string>> cancelled = DictionaryFormExtractor.ExtractForms(
            largeDict,
            lowercaseEntries: true,
            normalizeApostrophes: true,
            cts.Token);

        cancelled.AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
