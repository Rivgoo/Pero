using System.Globalization;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Formats.Ngrams;
using Pero.Testing.Shared.Assertions;
using Pero.Tools.Compiler.Models;

namespace Pero.Tests.Compiler.Models;

public sealed class NgramBuildOptionsTests
{
    public static TheoryData<Func<NgramBuildOptions>, string> SingleInvalidFieldCases => new()
    {
        { () => CreateValid() with { Language = default }, nameof(NgramBuildOptions.Language) },
        { () => CreateValid() with { OutputPath = "   " }, nameof(NgramBuildOptions.OutputPath) },
        { () => CreateValid() with { MinBigramFrequency = 0 }, nameof(NgramBuildOptions.MinBigramFrequency) },
        { () => CreateValid() with { MinTrigramFrequency = -1 }, nameof(NgramBuildOptions.MinTrigramFrequency) },
        { () => CreateValid() with { BoundaryMode = (NgramBoundaryMode)99 }, nameof(NgramBuildOptions.BoundaryMode) },
        { () => CreateValid() with { QuantizationMode = (NgramQuantizationMode)99 }, nameof(NgramBuildOptions.QuantizationMode) },
        { () => CreateValid() with { MinAdaptiveMaxLog = 0d }, nameof(NgramBuildOptions.MinAdaptiveMaxLog) },
        { () => CreateValid() with { MinAdaptiveMaxLog = double.NaN }, nameof(NgramBuildOptions.MinAdaptiveMaxLog) },
        { () => CreateValid() with { MinAdaptiveMaxLog = double.PositiveInfinity }, nameof(NgramBuildOptions.MinAdaptiveMaxLog) },
        { () => CreateValid() with { MaxMemoryUsageBytes = 0L }, nameof(NgramBuildOptions.MaxMemoryUsageBytes) },
        { () => CreateValid() with { AssumedMaxLog = -2d }, nameof(NgramBuildOptions.AssumedMaxLog) },
        { () => CreateValid() with { AssumedMaxLog = double.NaN }, nameof(NgramBuildOptions.AssumedMaxLog) },
        { () => CreateValid() with { MaxDegreeOfParallelism = 0 }, nameof(NgramBuildOptions.MaxDegreeOfParallelism) },
        { () => CreateValid() with { MaxOpenMergeStreams = 3 }, nameof(NgramBuildOptions.MaxOpenMergeStreams) },
        { () => CreateValid() with { MaxOpenMergeStreams = 513 }, nameof(NgramBuildOptions.MaxOpenMergeStreams) }
    };

    [Fact]
    public void DefaultsAndEffectiveCulture_MatchSpecification()
    {
        NgramBuildOptions options = CreateValid();
        options.MinBigramFrequency.Should().Be(10);
        options.MinTrigramFrequency.Should().Be(7);
        options.BoundaryMode.Should().Be(NgramBoundaryMode.StrictWordContiguous);
        options.QuantizationMode.Should().Be(NgramQuantizationMode.AdaptiveCorpusMax);
        options.MinAdaptiveMaxLog.Should().Be(10.0d);
        options.MaxMemoryUsageBytes.Should().Be(2_147_483_648L);
        options.AssumedMaxLog.Should().Be(NgramFormatConstants.DefaultMaxLogCount);
        options.NormalizeApostrophes.Should().BeTrue();
        options.MaxOpenMergeStreams.Should().Be(64);
        options.EffectiveCulture.Should().Be(CultureInfo.InvariantCulture);

        CultureInfo ukCulture = CultureInfo.GetCultureInfo("uk-UA");
        NgramBuildOptions localized = options with { NormalizationCulture = ukCulture };
        localized.EffectiveCulture.Should().Be(ukCulture);

        options.Validate().AssertSuccess();
    }

    [Theory]
    [MemberData(nameof(SingleInvalidFieldCases))]
    public void Validate_SingleInvalidField_ReturnsExactFieldError(
        Func<NgramBuildOptions> optionsFactory,
        string expectedPropertyName)
    {
        Result outcome = optionsFactory().Validate();
        outcome.AssertValidationFailure(expectedPropertyName);
    }

    [Fact]
    public void Validate_BoundaryMergeStreamLimitsFourAndFiveHundredTwelve_Pass()
    {
        (CreateValid() with { MaxOpenMergeStreams = 4 }).Validate().AssertSuccess();
        (CreateValid() with { MaxOpenMergeStreams = 512 }).Validate().AssertSuccess();
    }

    [Fact]
    public void Validate_MultipleInvalidFields_AggregatesAllIntoValidationError()
    {
        var invalid = new NgramBuildOptions
        {
            Language = default,
            OutputPath = string.Empty,
            MinBigramFrequency = 0,
            MinTrigramFrequency = 0,
            MaxOpenMergeStreams = 1000
        };

        Result outcome = invalid.Validate();
        outcome.AssertValidationFailure(
            nameof(NgramBuildOptions.Language),
            nameof(NgramBuildOptions.OutputPath),
            nameof(NgramBuildOptions.MinBigramFrequency),
            nameof(NgramBuildOptions.MinTrigramFrequency),
            nameof(NgramBuildOptions.MaxOpenMergeStreams));

        Error root = outcome.Error!;
        root.Should().BeOfType<ValidationError>();
    }

    private static NgramBuildOptions CreateValid() =>
        new()
        {
            Language = LanguageCode.UkUa,
            OutputPath = "uk_UA.perongram"
        };
}
