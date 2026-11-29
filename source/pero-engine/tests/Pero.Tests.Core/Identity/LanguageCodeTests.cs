using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Core.Identity;

public sealed class LanguageCodeTests
{
    [Theory]
    [InlineData("uk-UA", "uk-UA", "uk")]
    [InlineData("uk_ua", "uk-UA", "uk")]
    [InlineData("  UK_ua  ", "uk-UA", "uk")]
    [InlineData("en-us", "en-US", "en")]
    [InlineData("uk", "uk", "uk")]
    [InlineData("sr_latn_rs", "sr-Latn-RS", "sr")]
    [InlineData("es_419", "es-419", "es")]
    public void Parse_ValidBcp47Inputs_CanonicalizesTagAndPrimaryLanguage(
        string rawInput,
        string expectedCanonical,
        string expectedPrimary)
    {
        Result<LanguageCode> result = LanguageCode.Parse(rawInput);

        LanguageCode code = result.AssertSuccess();
        code.Value.Should().Be(expectedCanonical);
        code.PrimaryLanguage.Should().Be(expectedPrimary);
        code.ToString().Should().Be(expectedCanonical);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a")]
    [InlineData("ukra")]
    [InlineData("123")]
    [InlineData("uk-U")]
    [InlineData("uk-123456789")]
    [InlineData("uk-a-b-c-d")]
    [InlineData("ук-УА")]
    [InlineData("uk-U$")]
    public void Parse_InvalidInputs_ReturnsValidationError(string? rawInput)
    {
        Result<LanguageCode> result = LanguageCode.Parse(rawInput);
        result.AssertFailure(ErrorType.Validation, "Language.InvalidCode");
    }

    [Fact]
    public void WellKnownCodes_MatchCanonicalParsing()
    {
        LanguageCode.UkUa.Should().Be(LanguageCode.Parse("uk_ua").AssertSuccess());
        LanguageCode.EnUs.Should().Be(LanguageCode.Parse("EN-us").AssertSuccess());
    }
}
