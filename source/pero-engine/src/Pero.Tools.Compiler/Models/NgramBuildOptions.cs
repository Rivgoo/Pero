using System.Globalization;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Formats.Ngrams;

namespace Pero.Tools.Compiler.Models;

/// <summary>
/// Configuration governing offline <c>.perongram</c> corpus harvesting, boundary isolation,
/// memory spill limits, hierarchical merge fan-in, and logarithmic quantization.
/// </summary>
public sealed record NgramBuildOptions
{
    public LanguageCode Language { get; init; }
    public required string OutputPath { get; init; }
    public string? TempDirectory { get; init; }
    public int MinBigramFrequency { get; init; } = 10;
    public int MinTrigramFrequency { get; init; } = 7;
    public NgramBoundaryMode BoundaryMode { get; init; } = NgramBoundaryMode.StrictWordContiguous;
    public NgramQuantizationMode QuantizationMode { get; init; } = NgramQuantizationMode.AdaptiveCorpusMax;
    public double MinAdaptiveMaxLog { get; init; } = 10.0;
    public long MaxMemoryUsageBytes { get; init; } = 2_147_483_648L;
    public double AssumedMaxLog { get; init; } = NgramFormatConstants.DefaultMaxLogCount;
    public bool NormalizeApostrophes { get; init; } = true;
    public int MaxDegreeOfParallelism { get; init; } = Environment.ProcessorCount;
    public int MaxOpenMergeStreams { get; init; } = 64;
    public CultureInfo? NormalizationCulture { get; init; }

    public CultureInfo EffectiveCulture =>
        NormalizationCulture ?? CultureInfo.InvariantCulture;

    public Result Validate()
    {
        List<Error> errors = [];

        if (string.IsNullOrWhiteSpace(Language.Value))
        {
            errors.Add(new FieldError(
                nameof(Language),
                ValidationRuleCodes.NotEmpty,
                "Target language code must be specified."));
        }

        if (string.IsNullOrWhiteSpace(OutputPath))
        {
            errors.Add(new FieldError(
                nameof(OutputPath),
                ValidationRuleCodes.NotEmpty,
                "Output path cannot be empty."));
        }

        if (MinBigramFrequency < 1)
        {
            errors.Add(new FieldError(
                nameof(MinBigramFrequency),
                ValidationRuleCodes.MustBePositive,
                "Minimum bigram frequency must be at least 1."));
        }

        if (MinTrigramFrequency < 1)
        {
            errors.Add(new FieldError(
                nameof(MinTrigramFrequency),
                ValidationRuleCodes.MustBePositive,
                "Minimum trigram frequency must be at least 1."));
        }

        if (!Enum.IsDefined(BoundaryMode))
        {
            errors.Add(new FieldError(
                nameof(BoundaryMode),
                ValidationRuleCodes.AllowedValues,
                "N-gram boundary mode is undefined."));
        }

        if (!Enum.IsDefined(QuantizationMode))
        {
            errors.Add(new FieldError(
                nameof(QuantizationMode),
                ValidationRuleCodes.AllowedValues,
                "N-gram quantization mode is undefined."));
        }

        if (!double.IsFinite(MinAdaptiveMaxLog) || MinAdaptiveMaxLog <= 0d)
        {
            errors.Add(new FieldError(
                nameof(MinAdaptiveMaxLog),
                ValidationRuleCodes.MustBePositive,
                "Minimum adaptive log denominator must be finite and positive."));
        }

        if (MaxMemoryUsageBytes <= 0)
        {
            errors.Add(new FieldError(
                nameof(MaxMemoryUsageBytes),
                ValidationRuleCodes.MustBePositive,
                "Maximum memory limit must be strictly positive."));
        }

        if (!double.IsFinite(AssumedMaxLog) || AssumedMaxLog <= 0d)
        {
            errors.Add(new FieldError(
                nameof(AssumedMaxLog),
                ValidationRuleCodes.MustBePositive,
                "Assumed maximum log frequency must be finite and positive."));
        }

        if (MaxDegreeOfParallelism < 1)
        {
            errors.Add(new FieldError(
                nameof(MaxDegreeOfParallelism),
                ValidationRuleCodes.MustBePositive,
                "Degree of parallelism must be at least 1."));
        }

        if (MaxOpenMergeStreams is < 4 or > 512)
        {
            errors.Add(new FieldError(
                nameof(MaxOpenMergeStreams),
                ValidationRuleCodes.OutOfRange,
                "Maximum simultaneous open merge streams must be between 4 and 512."));
        }

        if (errors.Count == 0)
            return Result.Ok();

        return errors.Count == 1
            ? Result.Bad(errors[0])
            : Result.Bad(ValidationError.FromErrors(errors));
    }
}
