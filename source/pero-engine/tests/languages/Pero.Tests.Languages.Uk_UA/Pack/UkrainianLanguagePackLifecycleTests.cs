using Pero.Core.Common.Errors;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Resources;
using Pero.Engine;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Languages.Uk_UA.Pack;

public sealed class UkrainianLanguagePackLifecycleTests
{
    [Fact]
    public async Task BuildRuntimeAsync_WhenNgramMissingOrCorruptedOrIoError_FallsBackToUnigramWithWarning()
    {
        IResourceProvider embedded = UkrainianLanguagePack.CreateEmbeddedResourceProvider();

        await VerifyDegradedNgramAsync(
            new InMemoryResourceProvider().WithFallback(embedded).WithMissing("uk_UA.perongram"),
            expectedWarningCode: "UK_NGRAM_MISSING");

        await VerifyDegradedNgramAsync(
            new InMemoryResourceProvider().WithFallback(embedded).WithBytes("uk_UA.perongram", [0x01, 0x02, 0x03]),
            expectedWarningCode: "UK_NGRAM_LOAD_FAILED");

        await VerifyDegradedNgramAsync(
            new InMemoryResourceProvider().WithFallback(embedded).WithIoFailure("uk_UA.perongram", "Disk read error"),
            expectedWarningCode: "UK_NGRAM_IO_ERROR");
    }

    [Fact]
    public async Task BuildRuntimeAsync_WhenAnagramMissingOrCorruptedOrIoError_FallsBackCleanlyWithWarning()
    {
        IResourceProvider embedded = UkrainianLanguagePack.CreateEmbeddedResourceProvider();

        await VerifyDegradedAnagramAsync(
            new InMemoryResourceProvider().WithFallback(embedded).WithMissing("uk_UA.peroanagram"),
            expectedWarningCode: "UK_ANAGRAM_MISSING");

        await VerifyDegradedAnagramAsync(
            new InMemoryResourceProvider().WithFallback(embedded).WithBytes("uk_UA.peroanagram", [0x01, 0x02, 0x03]),
            expectedWarningCode: "UK_ANAGRAM_LOAD_FAILED");

        await VerifyDegradedAnagramAsync(
            new InMemoryResourceProvider().WithFallback(embedded).WithIoFailure("uk_UA.peroanagram", "Disk read error"),
            expectedWarningCode: "UK_ANAGRAM_IO_ERROR");
    }

    [Fact]
    public async Task BuildRuntimeAsync_WhenRequiredDictionaryOrJsonAssetsMissingOrInvalid_ReturnsCleanFailure()
    {
        IResourceProvider embedded = UkrainianLanguagePack.CreateEmbeddedResourceProvider();
        var pack = new UkrainianLanguagePack();
        var logger = new RecordingPeroLogger();

        var noDictProvider = new InMemoryResourceProvider().WithFallback(embedded).WithMissing("uk_UA.perodic");
        (await pack.BuildRuntimeAsync(noDictProvider, logger))
            .AssertFailure(ErrorType.ResourceUnavailable, "Resource.Missing");

        var noSegProvider = new InMemoryResourceProvider().WithFallback(embedded).WithMissing("segmentation.json");
        (await pack.BuildRuntimeAsync(noSegProvider, logger))
            .AssertFailure(ErrorType.ResourceUnavailable, "Resource.Missing");

        var badJsonProvider = new InMemoryResourceProvider().WithFallback(embedded).WithUtf8("artifacts.json", "{ broken json");
        (await pack.BuildRuntimeAsync(badJsonProvider, logger))
            .AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        var badSchemaProvider = new InMemoryResourceProvider().WithFallback(embedded)
            .WithUtf8("penalty_matrix.json", "{\"alphabet\": []}");
        (await pack.BuildRuntimeAsync(badSchemaProvider, logger))
            .AssertFailure(ErrorType.Validation, "PenaltyMatrix.EmptyAlphabet");

        var badWeightsProvider = new InMemoryResourceProvider().WithFallback(embedded)
            .WithUtf8("spelling_scoring.json", "{\"weights\": {\"alphaEdit\": -5}}");
        (await pack.BuildRuntimeAsync(badWeightsProvider, logger))
            .AssertFailure(ErrorType.Validation, "ScoringWeights.Invalid");

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Func<Task> cancelled = () => pack.BuildRuntimeAsync(embedded, logger, cts.Token);
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
    }

    private static async Task VerifyDegradedNgramAsync(IResourceProvider provider, string expectedWarningCode)
    {
        using var engine = new PeroEngine(new RecordingPeroLogger());
        engine.RegisterLanguagePack(new UkrainianLanguagePack()).AssertSuccess();

        LanguageInitializationReport initReport = (await engine.InitializeLanguageAsync(LanguageCode.UkUa, provider)).AssertSuccess();

        initReport.Warnings.Should().Contain(w => w.Code == expectedWarningCode);
        initReport.Metadata.Capabilities.HasFlag(LanguageCapabilities.NgramContextRanking).Should().BeFalse();
        initReport.Metadata.Capabilities.HasFlag(LanguageCapabilities.SpellCheck).Should().BeTrue();
        initReport.Metadata.BigramCount.Should().Be(0L);
        initReport.Metadata.TrigramCount.Should().Be(0L);

        AnalysisReport run = engine.Analyze(new AnalysisCommand("Првит світ.", LanguageCode.UkUa)).AssertSuccess();
        run.Diagnostics.Should().NotBeEmpty();
    }

    private static async Task VerifyDegradedAnagramAsync(IResourceProvider provider, string expectedWarningCode)
    {
        using var engine = new PeroEngine(new RecordingPeroLogger());
        engine.RegisterLanguagePack(new UkrainianLanguagePack()).AssertSuccess();

        LanguageInitializationReport initReport = (await engine.InitializeLanguageAsync(LanguageCode.UkUa, provider)).AssertSuccess();

        initReport.Warnings.Should().ContainSingle().Which.Code.Should().Be(expectedWarningCode);
        initReport.Metadata.Capabilities.HasFlag(LanguageCapabilities.SpellCheck).Should().BeTrue();

        AnalysisReport run = engine.Analyze(new AnalysisCommand("Шоооо це було?", LanguageCode.UkUa)).AssertSuccess();
        run.Diagnostics.Should().ContainSingle();
        run.Diagnostics[0].Fixes[0].Edits[0].ReplacementText.Should().Be("Шо");
    }
}
