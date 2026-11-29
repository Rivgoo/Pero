using System.Globalization;
using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Formats.Dictionary;
using Pero.Testing.Shared.Assertions;
using Pero.Tests.Compiler.Fakes;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Fst;

public sealed class FstSuffixDictionaryParserTests
{
    private static readonly string[] _basicMalformedSample =
    [
        "",
        "   ",
        "onlyone",
        "two fields",
        "Книга книга noun:v_naz",
        "книги книга noun:v_rod"
    ];

    private static readonly string[] _apostropheAndCultureSample =
    [
        "М’ЯЧ МʼЯЧ noun",
        "ІНДИК ІНДИК noun",
        new string('я', 270) + " " + new string('я', 270) + " noun"
    ];

    [Fact]
    public void Parse_ValidEntriesAndFrequencies_BuildsDeduplicatedRulesParadigmsAndSubtreeMaxFreqs()
    {
        var plugin = new StubMorphologyCompilerPlugin();
        var parser = new FstSuffixDictionaryParser(plugin);
        var options = new FstBuildOptions(LanguageCode.UkUa, skipMalformedLines: true);

        var frequencies = new Dictionary<string, byte>(StringComparer.Ordinal)
        {
            ["книга"] = 12,
            ["книги"] = 29
        };

        string[] lines =
        [
            "книга книга noun:v_naz",
            "книги книга noun:v_rod",
            "книги книга noun:v_naz:p",
            "читати читати verb:inf",
            "читаю читати verb:pres"
        ];

        FstSuffixDictionaryBuildData data = parser.Parse(lines, options, frequencies).AssertSuccess();

        data.EntryCount.Should().Be(4u);
        data.LemmaCount.Should().Be(2u);
        data.TagsetsCount.Should().Be(5);
        data.Paradigms.Should().HaveCount(2);
        data.ForwardRoot.Should().NotBeNull();
        data.LemmaRoot.Should().NotBeNull();
        data.ForwardRoot!.MaxFrequencyInSubtree.Should().Be(29);
    }

    [Fact]
    public void ParseEntries_SeekableAndUnseekableStreamsWithBomAndMalformedLines_WorkCleanly()
    {
        var plugin = new StubMorphologyCompilerPlugin();
        var parser = new FstSuffixDictionaryParser(plugin);
        string content = string.Join('\n', _basicMalformedSample);
        byte[] bomBytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(content)];

        var seekProgress = new RecordingProgress<FstBuildProgress>();
        using (var seekable = new MemoryStream(bomBytes))
        {
            FstSuffixDictionaryBuildData data = parser.ParseEntries(
                seekable,
                new FstBuildOptions(LanguageCode.UkUa, skipMalformedLines: true),
                seekProgress).AssertSuccess();

            data.EntryCount.Should().Be(2u);
            data.SkippedLinesCount.Should().Be(2);
            seekProgress.Reports.Should().Contain(p => p.Phase == FstBuildPhase.ParsingEntries);
            seekProgress.Reports.Should().Contain(p => p.Phase == FstBuildPhase.BuildingParadigms);
        }

        using (var unseekable = new UnseekableReadStream(bomBytes))
        {
            FstSuffixDictionaryBuildData data = parser.ParseEntries(
                unseekable,
                new FstBuildOptions(LanguageCode.UkUa, skipMalformedLines: true)).AssertSuccess();

            data.EntryCount.Should().Be(2u);
        }

        using (var nonReadable = new NonReadableStream())
        {
            parser.ParseEntries(nonReadable, new FstBuildOptions(LanguageCode.UkUa))
                .AssertFailure(ErrorType.Validation, "Compiler.NonReadableStream");
        }
    }

    [Fact]
    public void ParseEntries_WhenSkipMalformedLinesFalse_ReturnsExactLineNumberAndTruncatedPreview()
    {
        var parser = new FstSuffixDictionaryParser(new StubMorphologyCompilerPlugin());
        string longBadLine = new('x', 100);
        string[] lines = ["слово слово noun", longBadLine];

        Error err = parser.ParseEntries(
            lines,
            new FstBuildOptions(LanguageCode.UkUa, skipMalformedLines: false))
            .AssertFailure(ErrorType.Format, "Compiler.MalformedDictionaryLine");

        err.Parameters!["lineNumber"].Should().Be(2);
        string preview = (string)err.Parameters["preview"];
        preview.Length.Should().Be(83);
        preview.Should().EndWith("...");
    }

    [Fact]
    public void ParseEntries_HandlesNormalizationOptionsHeapLongEntriesAndEmptyInput()
    {
        var parser = new FstSuffixDictionaryParser(new StubMorphologyCompilerPlugin());
        var options = new FstBuildOptions(
            LanguageCode.UkUa,
            lowercaseEntries: true,
            normalizationCulture: CultureInfo.GetCultureInfo("uk-UA"),
            normalizeApostrophes: true);

        FstSuffixDictionaryBuildData data = parser.ParseEntries(_apostropheAndCultureSample, options).AssertSuccess();
        data.FormMap.Keys.Should().Contain("м'яч");
        data.FormMap.Keys.Should().Contain("індик");
        data.FormMap.Keys.Should().Contain(new string('я', 270));

        // Preserves uppercase & typographic apostrophes when disabled
        var rawParser = new FstSuffixDictionaryParser(new StubMorphologyCompilerPlugin());
        var preserveOptions = new FstBuildOptions(
            LanguageCode.UkUa,
            lowercaseEntries: false,
            normalizeApostrophes: false);

        FstSuffixDictionaryBuildData rawData = rawParser.ParseEntries(["М’ЯЧ М’ЯЧ noun"], preserveOptions).AssertSuccess();
        rawData.FormMap.Keys.Should().Contain("М’ЯЧ");

        rawParser.ParseEntries(["", "   "], new FstBuildOptions(LanguageCode.UkUa))
            .AssertFailure(ErrorType.Validation, "Compiler.EmptyDictionarySource");
    }

    [Fact]
    public void ParseEntries_PropagatesPluginValidationAndSerializationErrors()
    {
        var failAddPlugin = new StubMorphologyCompilerPlugin { FailOnTagString = "bad_tag" };
        var parser1 = new FstSuffixDictionaryParser(failAddPlugin);
        parser1.ParseEntries(["слово слово bad_tag"], new FstBuildOptions(LanguageCode.UkUa))
            .AssertFailure(ErrorType.Format, "Compiler.InvalidStubTag");

        var failSerializePlugin = new StubMorphologyCompilerPlugin
        {
            InjectedSerializeError = Error.Format("Plugin.SerializeBoom", "Failed to serialize tags.")
        };
        var parser2 = new FstSuffixDictionaryParser(failSerializePlugin);
        parser2.ParseEntries(["слово слово noun"], new FstBuildOptions(LanguageCode.UkUa))
            .AssertFailure(ErrorType.Format, "Plugin.SerializeBoom");

        new FstSuffixDictionaryParser(new StubMorphologyCompilerPlugin())
            .ParseEntries(["a a noun"], new FstBuildOptions(default))
            .AssertValidationFailure(nameof(FstBuildOptions.Language));
    }

    [Fact]
    public void ParseEntries_EnforcesForwardRuleLimitAndParadigmLimit()
    {
        var parserForRules = new FstSuffixDictionaryParser(new StubMorphologyCompilerPlugin());
        Error ruleErr = parserForRules.ParseEntries(
            GenerateDistinctRuleLines(FstFormatConstants.MaxRulesCount + 1),
            new FstBuildOptions(LanguageCode.UkUa, lowercaseEntries: false))
            .AssertFailure(ErrorType.Format, "Compiler.RuleLimitExceeded");

        ruleErr.Parameters!["ruleKind"].Should().Be("forward");
        ruleErr.Parameters["maxCount"].Should().Be(FstFormatConstants.MaxRulesCount);

        var parserForParadigms = new FstSuffixDictionaryParser(new StubMorphologyCompilerPlugin());
        Error paradigmErr = parserForParadigms.ParseEntries(
            GenerateUniqueParadigmLines(FstFormatConstants.MaxParadigmsCount + 1),
            new FstBuildOptions(LanguageCode.UkUa, lowercaseEntries: false))
            .AssertFailure(ErrorType.Format, "Compiler.ParadigmLimitExceeded");

        paradigmErr.Description.Should().Contain("65535");
    }

    [Fact]
    public void ParseEntriesAndTreeBuild_EmitProgressAcrossStrideAndHonorCancellation()
    {
        var parser = new FstSuffixDictionaryParser(new StubMorphologyCompilerPlugin());
        var progress = new RecordingProgress<FstBuildProgress>();
        var options = new FstBuildOptions(LanguageCode.UkUa, lowercaseEntries: false);

        IEnumerable<string> lines = Enumerable.Range(0, 17_000)
            .Select(static i => string.Create(CultureInfo.InvariantCulture, $"w{i:D5} w{i:D5} noun"));

        FstSuffixDictionaryBuildData data = parser.ParseEntries(lines, options, totalInputBytes: 300_000, progress).AssertSuccess();
        parser.BuildForwardTree(data, null, progress);
        parser.BuildLemmaTree(data, progress);

        progress.Reports.Should().Contain(p => p.Phase == FstBuildPhase.ParsingEntries);
        progress.Reports.Should().Contain(p => p.Phase == FstBuildPhase.BuildingForwardDawg);
        progress.Reports.Should().Contain(p => p.Phase == FstBuildPhase.BuildingLemmaDawg);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Action cancelledParse = () => parser.ParseEntries(lines, options, 0, null, cts.Token);
        cancelledParse.Should().ThrowExactly<OperationCanceledException>();
    }

    private static IEnumerable<string> GenerateDistinctRuleLines(int count)
    {
        for (int i = 0; i < count; i++)
            yield return string.Create(CultureInfo.InvariantCulture, $"f{i} z{i} noun");
    }

    private static IEnumerable<string> GenerateUniqueParadigmLines(int lemmaCount)
    {
        const int alphabetLen = 82; // C(82, 3) = 88,560 > 65,536 using only 82 caseless suffix chars
        int emitted = 0;

        for (int a = 0; a < alphabetLen && emitted < lemmaCount; a++)
        {
            char cA = (char)('\u4E00' + a);
            for (int b = a + 1; b < alphabetLen && emitted < lemmaCount; b++)
            {
                char cB = (char)('\u4E00' + b);
                for (int c = b + 1; c < alphabetLen && emitted < lemmaCount; c++)
                {
                    char cC = (char)('\u4E00' + c);
                    string lemma = string.Create(CultureInfo.InvariantCulture, $"l{emitted}");
                    yield return $"{lemma}{cA} {lemma} noun";
                    yield return $"{lemma}{cB} {lemma} noun";
                    yield return $"{lemma}{cC} {lemma} noun";
                    emitted++;
                }
            }
        }
    }
}
