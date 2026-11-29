using System.Globalization;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;

namespace Pero.Tools.Compiler.Models;

/// <summary>
/// Configuration governing offline <c>.perodic</c> FST morphological dictionary compilation.
/// Defaults are calibrated for runtime casing and canonical apostrophe parity.
/// </summary>
public sealed record FstBuildOptions
{
    public FstBuildOptions(
        LanguageCode language,
        bool skipMalformedLines = true,
        bool lowercaseEntries = true,
        CultureInfo? normalizationCulture = null,
        bool normalizeApostrophes = true)
    {
        Language = language;
        SkipMalformedLines = skipMalformedLines;
        LowercaseEntries = lowercaseEntries;
        NormalizationCulture = normalizationCulture;
        NormalizeApostrophes = normalizeApostrophes;
    }

    public LanguageCode Language { get; }
    public bool SkipMalformedLines { get; }
    public bool LowercaseEntries { get; }
    public CultureInfo? NormalizationCulture { get; }
    public bool NormalizeApostrophes { get; }

    public CultureInfo EffectiveCulture =>
        NormalizationCulture ?? CultureInfo.InvariantCulture;

    public Result Validate()
    {
        if (string.IsNullOrWhiteSpace(Language.Value))
        {
            return new FieldError(
                nameof(Language),
                ValidationRuleCodes.NotEmpty,
                "Target language code must be specified for FST compilation.");
        }

        return Result.Ok();
    }
}
