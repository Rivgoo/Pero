using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Pero.Core.Common.Errors;
using Pero.Core.Resources;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Languages.Uk_UA.Configuration;

public sealed class UkrainianAssetDeserializationTests
{
    [Fact]
    public async Task EmbeddedJsonAssets_AllDeserializeAndValidateCleanly()
    {
        IResourceProvider provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();

        SegmentationAssetDto segDto = await LoadAsync(provider, "segmentation.json", UkAssetsJsonContext.Default.SegmentationAssetDto);
        var segmentation = UkrainianSegmentationProfile.FromDto(segDto);
        segmentation.Terminators.Should().Contain([".", "!", "?", "?!", "!!!", "...."]);
        segmentation.ClosingQuotes.Should().Contain(["»", "“", "”", ")"]);
        segmentation.StructuralAbbreviations.Should().Contain(["вул", "т.д", "с.-г"]);
        segmentation.TitleAbbreviations.Should().Contain(["проф", "член-кор"]);
        segmentation.UnitAbbreviations.Should().Contain(["грн", "км/год", "м/с"]);
        segmentation.CompoundTokens.Should().Contain(["р-н", "м/с", "км/год"]);

        ReduplicationsAssetDto redDto = await LoadAsync(provider, "reduplications.json", UkAssetsJsonContext.Default.ReduplicationsAssetDto);
        redDto.ValidReduplications.Should().Contain(["ледь", "тихо", "білий"]);

        ArtifactsAssetDto artDto = await LoadAsync(provider, "artifacts.json", UkAssetsJsonContext.Default.ArtifactsAssetDto);
        ArtifactsProfile artifacts = ArtifactsProfile.FromDto(artDto).AssertSuccess();
        artifacts.HomoglyphMap.Should().ContainKey('B').And.ContainKey('a');
        artifacts.HomoglyphMap['B'].Should().Be('В');
        artifacts.LayoutMap[';'].Should().Be('ж');
        artifacts.LatinExclusionWords.Should().Contain(["her", "key", "in", "if", "vs", "ru"]);

        NumbersUnitsAssetDto numDto = await LoadAsync(provider, "numbers_units.json", UkAssetsJsonContext.Default.NumbersUnitsAssetDto);
        NumbersUnitsProfile numProfile = NumbersUnitsProfile.FromDto(numDto).AssertSuccess();
        numProfile.CyrillicToLatinRoman['Х'].Should().Be('X');
        numProfile.AlphanumericUnitExceptions.Should().Contain(["d", "k", "g", "px", "rem"]);
        numProfile.EndingFixes["ого"].Should().Be("го");

        CapitalizationExceptionsAssetDto capDto = await LoadAsync(provider, "capitalization_exceptions.json", UkAssetsJsonContext.Default.CapitalizationExceptionsAssetDto);
        capDto.BrandAndTechnicalExceptions.Should().Contain(["iPhone", "macOS", "GitHub", "ПриватБанк"]);

        MorphologyAgreementAssetDto morphDto = await LoadAsync(provider, "morphology_agreement.json", UkAssetsJsonContext.Default.MorphologyAgreementAssetDto);
        MorphologyAgreementProfile morphProfile = MorphologyAgreementProfile.FromDto(morphDto).AssertSuccess();
        morphProfile.PrepositionCases["до"].Should().Equal(GrammarCase.Genitive);
        morphProfile.NumeralAgreements["два"].Cases.Should().Contain(GrammarCase.Genitive);

        PunctuationAssetDto punctDto = await LoadAsync(provider, "punctuation_rules.json", UkAssetsJsonContext.Default.PunctuationAssetDto);
        PunctuationProfile punctProfile = PunctuationProfile.FromDto(punctDto).AssertSuccess();
        punctProfile.StrictParentheticals.Should().Contain(["мабуть", "на жаль", "по-перше"]);
        punctProfile.CompoundSubordinatingConjunctions.Should().Contain(["тому що", "незважаючи на те що"]);
        punctProfile.FixedNonCommaIdioms.Should().Contain(["ні риба ні м'ясо", "голодний як вовк"]);
        punctProfile.VerbHeadedNonCommaIdioms.Should().Contain(["роби що хочеш", "будь що буде"]);
        punctProfile.StrictModalPredicatives.Should().Contain(["треба", "можна", "варто"]);

        SpellingScoringAssetDto scoringDto = await LoadAsync(provider, "spelling_scoring.json", UkAssetsJsonContext.Default.SpellingScoringAssetDto);
        scoringDto.ToWeights().Validate().AssertSuccess();
    }

    [Fact]
    public void AssetMappers_RejectMalformedSchemasWithInvalidAssetSchemaError()
    {
        ArtifactsProfile.FromDto(new ArtifactsAssetDto { MinUnconditionalLayoutLength = 1 })
            .AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        ArtifactsProfile.FromDto(new ArtifactsAssetDto
        {
            HomoglyphMap = new Dictionary<string, string> { ["ab"] = "а" }
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        ArtifactsProfile.FromDto(new ArtifactsAssetDto
        {
            LayoutMap = new Dictionary<string, string> { ["q"] = "йй" }
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        ArtifactsProfile.FromDto(new ArtifactsAssetDto
        {
            OcrDigitMap = new Dictionary<string, OcrDigitReplacementDto>
            {
                ["0"] = new() { Lower = "о", Upper = "ОО" }
            }
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        ArtifactsProfile.FromDto(new ArtifactsAssetDto
        {
            AmbiguousOneReplacements = ["іі"]
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        NumbersUnitsProfile.FromDto(new NumbersUnitsAssetDto
        {
            CyrillicToLatinRoman = new Dictionary<string, string> { ["ХХ"] = "XX" }
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        NumbersUnitsProfile.FromDto(new NumbersUnitsAssetDto
        {
            ValidLatinRomanChars = ["IV"]
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        MorphologyAgreementProfile.FromDto(new MorphologyAgreementAssetDto { MaxExpandedFormsPerLemma = 0 })
            .AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        MorphologyAgreementProfile.FromDto(new MorphologyAgreementAssetDto
        {
            PrepositionCases = [new PrepositionCaseRuleDto { Preposition = "", Cases = [GrammarCase.Genitive] }]
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        MorphologyAgreementProfile.FromDto(new MorphologyAgreementAssetDto
        {
            NumeralAgreements = [new NumeralAgreementRuleDto { Numerals = [], Cases = [GrammarCase.Genitive] }]
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        PunctuationProfile.FromDto(new PunctuationAssetDto())
            .AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        PunctuationProfile.FromDto(new PunctuationAssetDto
        {
            SubordinatingConjunctions = ["що", "   "],
            AdversativeConjunctions = ["але"],
            CompoundSubordinatingConjunctions = ["тому що"]
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        PenaltyMatrixAssetMapper.ToDefinition(new PenaltyMatrixAssetDto { Alphabet = ["аб"] })
            .AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        PenaltyMatrixAssetMapper.ToDefinition(new PenaltyMatrixAssetDto { PhoneticPairs = [["а", "б", "в"]] })
            .AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        PenaltyMatrixAssetMapper.ToDefinition(new PenaltyMatrixAssetDto
        {
            KeyboardCoordinates = new Dictionary<string, KeyboardCoordDto> { ["аб"] = new() { X = 1, Y = 1 } }
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");
    }

    private static async Task<T> LoadAsync<T>(
        IResourceProvider provider,
        string fileName,
        JsonTypeInfo<T> jsonTypeInfo)
    {
        await using Stream? stream = await provider.OpenReadAsync(fileName);
        stream.Should().NotBeNull($"embedded resource '{fileName}' must exist");
        T? parsed = await JsonSerializer.DeserializeAsync(stream!, jsonTypeInfo);
        parsed.Should().NotBeNull();
        return parsed!;
    }
}
