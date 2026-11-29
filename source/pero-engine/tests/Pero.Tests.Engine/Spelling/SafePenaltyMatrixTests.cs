using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Engine.Spelling.Penalty;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Engine.Spelling;

public sealed class SafePenaltyMatrixTests
{
    [Fact]
    public void Create_InvalidDefinitions_ReturnExpectedValidationErrors()
    {
        SafePenaltyMatrix.Create(new PenaltyMatrixDefinition { Alphabet = [] })
            .AssertFailure(ErrorType.Validation, "PenaltyMatrix.EmptyAlphabet");

        SafePenaltyMatrix.Create(new PenaltyMatrixDefinition { Alphabet = ['а', 'б'], MaxKeyboardDistance = 0f })
            .AssertFailure(ErrorType.Validation, "PenaltyMatrix.InvalidWeights");

        SafePenaltyMatrix.Create(new PenaltyMatrixDefinition { Alphabet = ['а', 'б'], VowelInsertionCost = float.NaN })
            .AssertFailure(ErrorType.Validation, "PenaltyMatrix.InvalidWeights");

        SafePenaltyMatrix.Create(new PenaltyMatrixDefinition { Alphabet = ['а', 'а'] })
            .AssertFailure(ErrorType.Validation, "PenaltyMatrix.DuplicateAlphabetChar");

        SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = ['а', 'б'],
            CharAliases = new Dictionary<char, char> { ['’'] = '\'' }
        }).AssertFailure(ErrorType.Validation, "PenaltyMatrix.InvalidAliasTarget");

        SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = ['а', 'б'],
            CharAliases = new Dictionary<char, char> { ['б'] = 'а' }
        }).AssertFailure(ErrorType.Validation, "PenaltyMatrix.AliasShadowsAlphabet");
    }

    [Fact]
    public void GetSubstitutionCost_ExhaustiveAll65536Utf16Pairs_NeverThrowsOrReadsOutOfBounds()
    {
        SafePenaltyMatrix matrix = BuildTestMatrix(includeSparseFarUnicodeChar: false);

        for (int c = 0; c <= char.MaxValue; c++)
        {
            char ch = (char)c;
            float subCost = matrix.GetSubstitutionCost(ch, 'є');
            float reverseCost = matrix.GetSubstitutionCost('\'', ch);

            float.IsFinite(subCost).Should().BeTrue();
            float.IsFinite(reverseCost).Should().BeTrue();
            subCost.Should().BeGreaterThanOrEqualTo(0f);
            reverseCost.Should().BeGreaterThanOrEqualTo(0f);
        }
    }

    [Fact]
    public void DenseAndSparseLookupTables_ComputeIdenticalPhoneticKeyboardAndAliasCosts()
    {
        SafePenaltyMatrix dense = BuildTestMatrix(includeSparseFarUnicodeChar: false);
        SafePenaltyMatrix sparse = BuildTestMatrix(includeSparseFarUnicodeChar: true);

        foreach (SafePenaltyMatrix matrix in new[] { dense, sparse })
        {
            matrix.GetSubstitutionCost('а', 'а').Should().Be(0f);
            matrix.GetSubstitutionCost('’', '\'').Should().Be(0f);
            matrix.GetSubstitutionCost('е', 'и').Should().Be(0.20f);
            matrix.GetSubstitutionCost('ф', 'z').Should().Be(1.00f);

            // Distance between 'а' (3.5, 1.0) and 'п' (4.5, 1.0) is 1.0 -> 0.15 + 0.85 * (1.0 / 10.5)
            float expectedNeighbor = 0.15f + (0.85f * (1.0f / 10.5f));
            matrix.GetSubstitutionCost('а', 'п').Should().BeApproximately(expectedNeighbor, 1e-5f);

            matrix.GetInsertionCost('’').Should().Be(0.10f);
            matrix.GetInsertionCost('а').Should().Be(0.70f);
            matrix.GetInsertionCost('п').Should().Be(0.95f);

            matrix.GetDeletionCost('’').Should().Be(0.10f);
            matrix.GetDeletionCost('а').Should().Be(0.95f);

            matrix.GetPositionalMultiplier(0, 6).Should().Be(1.20f);
            matrix.GetPositionalMultiplier(2, 6).Should().Be(1.00f);
            matrix.GetPositionalMultiplier(4, 6).Should().Be(0.80f);
            matrix.GetPositionalMultiplier(1, 2).Should().Be(1.00f);
        }
    }

    private static SafePenaltyMatrix BuildTestMatrix(bool includeSparseFarUnicodeChar)
    {
        List<char> alphabet = ['а', 'е', 'є', 'и', 'п', 'ф', '\''];
        if (includeSparseFarUnicodeChar)
            alphabet.Add('\u4E00'); // Forces char span > 4096 -> FrozenDictionary sparse table

        var definition = new PenaltyMatrixDefinition
        {
            Alphabet = alphabet,
            CharAliases = new Dictionary<char, char> { ['’'] = '\'' },
            Vowels = new HashSet<char> { 'а', 'е', 'є', 'и' },
            PhoneticPairs = [('е', 'и')],
            InsertionCostOverrides = new Dictionary<char, float> { ['\''] = 0.10f },
            DeletionCostOverrides = new Dictionary<char, float> { ['\''] = 0.10f },
            KeyboardCoordinates = new Dictionary<char, (float X, float Y)>
            {
                ['а'] = (3.5f, 1.0f),
                ['п'] = (4.5f, 1.0f),
                ['ф'] = (0.5f, 1.0f)
            }
        };

        return SafePenaltyMatrix.Create(definition).AssertSuccess();
    }
}
