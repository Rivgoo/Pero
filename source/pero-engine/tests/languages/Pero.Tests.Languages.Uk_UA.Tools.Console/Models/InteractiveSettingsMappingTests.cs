using Pero.Core.Identity;
using Pero.Formats.Ngrams;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Tools.Console.Constants;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Testing.Shared.Assertions;
using Pero.Tools.Compiler.Models;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Models;

public sealed class InteractiveSettingsMappingTests
{
    [Fact]
    public void InteractiveCompileSettings_CreateDefaultAndToFstBuildOptions_MapAllSettingsCleanly()
    {
        InteractiveCompileSettings defaults = InteractiveCompileSettings.CreateDefault(
            "source.txt",
            "Compiled/source.perodic",
            "D:/corpus");

        defaults.SourceFilePath.Should().Be("source.txt");
        defaults.OutputPath.Should().Be("Compiled/source.perodic");
        defaults.CorpusDirectory.Should().Be("D:/corpus");
        defaults.CachePolicy.Should().Be(FrequencyCachePolicy.Auto);
        defaults.FilterCorpusByDictionary.Should().BeTrue();
        defaults.LowercaseEntries.Should().BeTrue();
        defaults.NormalizeApostrophes.Should().BeTrue();
        defaults.SkipMalformedLines.Should().BeTrue();
        defaults.MaxDegreeOfParallelism.Should().Be(Environment.ProcessorCount);
        defaults.VerifyAfterBuild.Should().BeTrue();
        defaults.DeployToLanguagePack.Should().BeFalse();
        defaults.ResolveDeployTargetFileName().Should().Be(AppConstants.DefaultDictionaryFileName);

        InteractiveCompileSettings nullCorpus = InteractiveCompileSettings.CreateDefault("a.txt", "a.perodic");
        nullCorpus.CorpusDirectory.Should().BeEmpty();

        defaults.SkipMalformedLines = false;
        defaults.LowercaseEntries = false;
        defaults.NormalizeApostrophes = false;

        FstBuildOptions options = defaults.ToFstBuildOptions();
        options.Validate().AssertSuccess();
        options.Language.Should().Be(LanguageCode.UkUa);
        options.SkipMalformedLines.Should().BeFalse();
        options.LowercaseEntries.Should().BeFalse();
        options.NormalizeApostrophes.Should().BeFalse();
        options.EffectiveCulture.Should().Be(UkrainianLexer.UkCulture);
    }

    [Fact]
    public void InteractiveNgramSettings_CreateDefaultAndToNgramBuildOptions_MapAllSettingsCleanly()
    {
        var memoryProfile = new SystemMemoryProfile(
            TotalAvailableBytes: 8L * 1024L * 1024L * 1024L,
            RecommendedSpillBudgetMb: 3_072,
            ProcessorCount: 12);

        InteractiveNgramSettings settings = InteractiveNgramSettings.CreateDefault(
            "uk_UA.perodic",
            "D:/corpus",
            "Compiled/uk_UA.perongram",
            ".cache/ngrams",
            memoryProfile);

        settings.DictionaryPath.Should().Be("uk_UA.perodic");
        settings.CorpusDirectory.Should().Be("D:/corpus");
        settings.OutputPath.Should().Be("Compiled/uk_UA.perongram");
        settings.TempDirectory.Should().Be(".cache/ngrams");
        settings.MinBigramFrequency.Should().Be(10);
        settings.MinTrigramFrequency.Should().Be(7);
        settings.BoundaryMode.Should().Be(NgramBoundaryMode.StrictWordContiguous);
        settings.QuantizationMode.Should().Be(NgramQuantizationMode.AdaptiveCorpusMax);
        settings.MinAdaptiveMaxLog.Should().Be(10.0d);
        settings.FixedAssumedMaxLog.Should().Be(NgramFormatConstants.DefaultMaxLogCount);
        settings.NormalizeApostrophes.Should().BeTrue();
        settings.MaxDegreeOfParallelism.Should().Be(12);
        settings.MemorySpillBudgetMb.Should().Be(3_072);
        settings.MaxOpenMergeStreams.Should().Be(64);
        settings.VerifyAfterBuild.Should().BeTrue();
        settings.DeployToLanguagePack.Should().BeFalse();
        settings.ResolveDeployTargetFileName().Should().Be(AppConstants.DefaultNgramFileName);

        settings.BoundaryMode = NgramBoundaryMode.SentenceBoundaryOnly;
        settings.QuantizationMode = NgramQuantizationMode.FixedAssumedMaxLog;
        settings.MaxOpenMergeStreams = 32;

        NgramBuildOptions options = settings.ToNgramBuildOptions();
        options.Validate().AssertSuccess();
        options.Language.Should().Be(LanguageCode.UkUa);
        options.OutputPath.Should().Be("Compiled/uk_UA.perongram");
        options.TempDirectory.Should().Be(".cache/ngrams");
        options.BoundaryMode.Should().Be(NgramBoundaryMode.SentenceBoundaryOnly);
        options.QuantizationMode.Should().Be(NgramQuantizationMode.FixedAssumedMaxLog);
        options.MaxMemoryUsageBytes.Should().Be(3_072L * 1024L * 1024L);
        options.MaxOpenMergeStreams.Should().Be(32);
        options.EffectiveCulture.Should().Be(UkrainianLexer.UkCulture);
    }

    [Fact]
    public void ProgressAndCacheModels_StoreExpectedValuesAndDefaults()
    {
        var progress = new CorpusProgress(3, 10, 512_000L, 1_024_000L, 42_000_000L);
        progress.ProcessedFiles.Should().Be(3);
        progress.TotalFiles.Should().Be(10);
        progress.ProcessedBytes.Should().Be(512_000L);
        progress.TotalBytes.Should().Be(1_024_000L);
        progress.CurrentMemoryBytes.Should().Be(42_000_000L);

        var cachePayload = new FrequencyCachePayload();
        cachePayload.CorpusDirectory.Should().BeEmpty();
        cachePayload.Frequencies.Should().BeEmpty();

        var testCase = new SpellingTestCase { Name = "T1", Input = "Првит", Expected = "Привіт" };
        var suite = new SpellingTestSuite { Cases = [testCase] };
        suite.Cases.Should().ContainSingle().Which.Expected.Should().Be("Привіт");

        AppConstants.MaxFrequencyBucket.Should().Be(31);
        AppConstants.DefaultDictionaryFileName.Should().Be("uk_UA.perodic");
        AppConstants.DefaultNgramFileName.Should().Be("uk_UA.perongram");
    }
}
