using System.Globalization;
using Pero.Core.Identity;
using Pero.Testing.Shared.Assertions;
using Pero.Tools.Compiler.Models;

namespace Pero.Tests.Compiler.Models;

public sealed class FstBuildOptionsTests
{
    [Fact]
    public void Constructor_DefaultsAndEffectiveCulture_BehaveAsContracted()
    {
        var defaults = new FstBuildOptions(LanguageCode.UkUa);
        defaults.Language.Should().Be(LanguageCode.UkUa);
        defaults.SkipMalformedLines.Should().BeTrue();
        defaults.LowercaseEntries.Should().BeTrue();
        defaults.NormalizeApostrophes.Should().BeTrue();
        defaults.NormalizationCulture.Should().BeNull();
        defaults.EffectiveCulture.Should().Be(CultureInfo.InvariantCulture);
        defaults.Validate().AssertSuccess();

        CultureInfo ukCulture = CultureInfo.GetCultureInfo("uk-UA");
        var custom = new FstBuildOptions(
            LanguageCode.UkUa,
            skipMalformedLines: false,
            lowercaseEntries: false,
            normalizationCulture: ukCulture,
            normalizeApostrophes: false);

        custom.SkipMalformedLines.Should().BeFalse();
        custom.LowercaseEntries.Should().BeFalse();
        custom.NormalizeApostrophes.Should().BeFalse();
        custom.EffectiveCulture.Should().Be(ukCulture);
        custom.Validate().AssertSuccess();
    }

    [Fact]
    public void Validate_WhenLanguageIsDefaultEmpty_ReturnsFieldValidationError()
    {
        var invalid = new FstBuildOptions(default);
        invalid.Validate().AssertValidationFailure(nameof(FstBuildOptions.Language));
    }
}
