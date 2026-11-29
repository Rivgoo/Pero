using Pero.Core.Common.Errors;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Observability;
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

        // 1. Missing N-gram -> succeeds with UK_NGRAM_MISSING warning
        await VerifyDegradedNgramAsync(
            new InMemoryResourceProvider().WithFallback(embedded).WithMissing("uk_UA.perongram"),
            expectedWarningCode: "UK_NGRAM_MISSING");

        // 2. Corrupted N-gram -> succeeds with UK_NGRAM_LOAD_FAILED warning
        await VerifyDegradedNgramAsync(
            new InMemoryResourceProvider().WithFallback(embedded).WithBytes("uk_UA.perongram", [0x01, 0x02, 0x03]),
            expectedWarningCode: "UK_NGRAM_LOAD_FAILED");

        // 3. I/O exception on N-gram -> succeeds with UK_NGRAM_IO_ERROR warning
        await VerifyDegradedNgramAsync(
            new InMemoryResourceProvider().WithFallback(embedded).WithIoFailure("uk_UA.perongram", "Disk read error"),
            expectedWarningCode: "UK_NGRAM_IO_ERROR");
    }

    [Fact]
    public async Task BuildRuntimeAsync_WhenRequiredDictionaryOrJsonAssetsMissingOrInvalid_ReturnsCleanFailure()
    {
        IResourceProvider embedded = UkrainianLanguagePack.CreateEmbeddedResourceProvider();
        var pack = new UkrainianLanguagePack();
        var logger = new RecordingPeroLogger();

        // Missing dictionary
        var noDictProvider = new InMemoryResourceProvider().WithFallback(embedded).WithMissing("uk_UA.perodic");
        (await pack.BuildRuntimeAsync(noDictProvider, logger))
            .AssertFailure(ErrorType.ResourceUnavailable, "Resource.Missing");

        // Missing JSON asset
        var noSegProvider = new InMemoryResourceProvider().WithFallback(embedded).WithMissing("segmentation.json");
        (await pack.BuildRuntimeAsync(noSegProvider, logger))
            .AssertFailure(ErrorType.ResourceUnavailable, "Resource.Missing");

        // Invalid JSON syntax
        var badJsonProvider = new InMemoryResourceProvider().WithFallback(embedded).WithUtf8("artifacts.json", "{ broken json");
        (await pack.BuildRuntimeAsync(badJsonProvider, logger))
            .AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        // Schema validation failure
        var badSchemaProvider = new InMemoryResourceProvider().WithFallback(embedded)
            .WithUtf8("penalty_matrix.json", "{\"alphabet\": []}");
        (await pack.BuildRuntimeAsync(badSchemaProvider, logger))
            .AssertFailure(ErrorType.Validation, "PenaltyMatrix.EmptyAlphabet");

        // Invalid scoring weights
        var badWeightsProvider = new InMemoryResourceProvider().WithFallback(embedded)
            .WithUtf8("spelling_scoring.json", "{\"weights\": {\"alphaEdit\": -5}}");
        (await pack.BuildRuntimeAsync(badWeightsProvider, logger))
            .AssertFailure(ErrorType.Validation, "ScoringWeights.Invalid");

        // Cancellation honored prior to asset loading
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

        initReport.Warnings.Should().ContainSingle().Which.Code.Should().Be(expectedWarningCode);
        initReport.Metadata.Capabilities.HasFlag(LanguageCapabilities.NgramContextRanking).Should().BeFalse();
        initReport.Metadata.Capabilities.HasFlag(LanguageCapabilities.SpellCheck).Should().BeTrue();
        initReport.Metadata.BigramCount.Should().Be(0L);
        initReport.Metadata.TrigramCount.Should().Be(0L);

        AnalysisReport run = engine.Analyze(new AnalysisCommand("Првит світ.", LanguageCode.UkUa)).AssertSuccess();
        run.Diagnostics.Should().NotBeEmpty();
    }
}
