using System.Globalization;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Formats.Anagrams;

namespace Pero.Tools.Compiler.Models;

/// <summary>
/// Configuration governing offline Format v1 <c>.peroanagram</c> sorted-signature index compilation.
/// </summary>
public sealed record AnagramBuildOptions
{
    public AnagramBuildOptions(
        LanguageCode language,
        int minWordLength = AnagramFormatConstants.DefaultMinWordLength,
        int maxWordLength = AnagramFormatConstants.DefaultMaxWordLength,
        int maxEntries = 180_000,
        byte minFrequency = 0,
        bool lowercaseEntries = true,
        bool normalizeApostrophes = true,
        CultureInfo? normalizationCulture = null)
    {
        Language = language;
        MinWordLength = minWordLength;
        MaxWordLength = maxWordLength;
        MaxEntries = maxEntries;
        MinFrequency = minFrequency;
        LowercaseEntries = lowercaseEntries;
        NormalizeApostrophes = normalizeApostrophes;
        NormalizationCulture = normalizationCulture;
    }

    public LanguageCode Language { get; }
    public int MinWordLength { get; }
    public int MaxWordLength { get; }
    public int MaxEntries { get; }
    public byte MinFrequency { get; }
    public bool LowercaseEntries { get; }
    public bool NormalizeApostrophes { get; }
    public CultureInfo? NormalizationCulture { get; }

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
                "Target language code must be specified for anagram index compilation."));
        }

        if (MinWordLength < 2)
        {
            errors.Add(new FieldError(
                nameof(MinWordLength),
                ValidationRuleCodes.OutOfRange,
                "Minimum anagram word length must be at least 2."));
        }

        if (MaxWordLength < MinWordLength || MaxWordLength > AnagramSignatureHasher.MaxStackWordLength)
        {
            errors.Add(new FieldError(
                nameof(MaxWordLength),
                ValidationRuleCodes.OutOfRange,
                "Maximum anagram word length must be >= MinWordLength and <= 64."));
        }

        if (MaxEntries < 1)
        {
            errors.Add(new FieldError(
                nameof(MaxEntries),
                ValidationRuleCodes.MustBePositive,
                "Maximum indexed entries must be strictly positive."));
        }

        if (errors.Count == 0)
            return Result.Ok();

        return errors.Count == 1
            ? Result.Bad(errors[0])
            : Result.Bad(ValidationError.FromErrors(errors));
    }
}
