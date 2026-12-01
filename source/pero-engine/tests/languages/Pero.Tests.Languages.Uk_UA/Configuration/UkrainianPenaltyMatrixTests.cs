using System.Text.Json;
using Pero.Core.Common.Errors;
using Pero.Core.Resources;
using Pero.Engine.Spelling.Penalty;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Dictionaries.Fuzzy;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Languages.Uk_UA.Configuration;

public sealed class UkrainianPenaltyMatrixTests
{
    [Fact]
    public async Task EmbeddedPenaltyMatrix_Builds34CharAnisotropicMatrix_AndSupportsAll65536CharsSafely()
    {
        IResourceProvider provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();
        await using Stream? stream = await provider.OpenReadAsync("penalty_matrix.json");
        stream.Should().NotBeNull();

        PenaltyMatrixAssetDto? dto = await JsonSerializer.DeserializeAsync(
            stream!,
            UkAssetsJsonContext.Default.PenaltyMatrixAssetDto);
        dto.Should().NotBeNull();

        SafePenaltyMatrix matrix = UkrainianPenaltyMatrixFactory.CreateFromDto(dto!).AssertSuccess();

        matrix.Alphabet.Should().HaveCount(34);
        matrix.Alphabet[0].Should().Be('а');
        matrix.Alphabet[4].Should().Be('ґ');
        matrix.Alphabet[7].Should().Be('є');
        matrix.Alphabet[^1].Should().Be('\'');
        matrix.Kinematics.HasBiomechanics.Should().BeTrue();

        // Cross-OS diacritic & phonetic cost verification
        matrix.GetSubstitutionCost('є', 'є').Should().Be(0f);
        matrix.GetSubstitutionCost('ґ', 'г').Should().Be(0.14f);
        matrix.GetSubstitutionCost('ґ', '\'').Should().Be(0.14f);
        matrix.GetSubstitutionCost('е', 'є').Should().Be(0.14f);
        matrix.GetSubstitutionCost('і', 'ї').Should().Be(0.14f);
        matrix.GetSubstitutionCost('е', 'и').Should().Be(0.20f);
        matrix.GetSubstitutionCost('’', '\'').Should().Be(0f);
        matrix.GetSubstitutionCost('ʼ', '\'').Should().Be(0f);

        // Biomechanics verification on staggered ЙЦУКЕН
        matrix.IsCrossHand('а', 'д').Should().BeTrue();
        matrix.IsCrossHand('п', 'р').Should().BeTrue();
        matrix.IsCrossHand('ф', 'в').Should().BeFalse();
        matrix.IsPhysicalNeighbor('и', 'м').Should().BeTrue();
        matrix.IsPhysicalNeighbor('в', 'а').Should().BeTrue();

        for (int c = 0; c <= char.MaxValue; c++)
        {
            char ch = (char)c;
            float costFromYe = matrix.GetSubstitutionCost('є', ch);
            float costFromGhe = matrix.GetSubstitutionCost('ґ', ch);
            float costFromApostrophe = matrix.GetSubstitutionCost('\'', ch);

            float.IsFinite(costFromYe).Should().BeTrue();
            float.IsFinite(costFromGhe).Should().BeTrue();
            float.IsFinite(costFromApostrophe).Should().BeTrue();
        }
    }

    [Fact]
    public void CreateFromDto_WhenValidationFails_PropagatesErrors()
    {
        UkrainianPenaltyMatrixFactory.CreateFromDto(new PenaltyMatrixAssetDto { Alphabet = [] })
            .AssertFailure(ErrorType.Validation, "PenaltyMatrix.EmptyAlphabet");

        UkrainianPenaltyMatrixFactory.CreateFromDto(new PenaltyMatrixAssetDto { CharAliases = new() { ["аб"] = "а" } })
            .AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");

        UkrainianPenaltyMatrixFactory.CreateFromDto(new PenaltyMatrixAssetDto
        {
            Alphabet = ["а"],
            KeyboardCoordinates = new() { ["а"] = new() { X = 1, Y = 1 } },
            KeyBiomechanics = new() { ["а"] = new() { Hand = "X", Finger = 1 } }
        }).AssertFailure(ErrorType.Format, "Format.InvalidAssetSchema");
    }
}
