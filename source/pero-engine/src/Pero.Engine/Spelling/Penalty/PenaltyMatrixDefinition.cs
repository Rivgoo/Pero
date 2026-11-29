namespace Pero.Engine.Spelling.Penalty;

/// <summary>
/// Declarative data model describing a language's canonical alphabet, keyboard geometry,
/// phonetic confusables, and weighted edit penalties.
/// </summary>
public sealed record PenaltyMatrixDefinition
{
    public required IReadOnlyList<char> Alphabet { get; init; }
    public IReadOnlyDictionary<char, char>? CharAliases { get; init; }
    public IReadOnlyDictionary<char, (float X, float Y)>? KeyboardCoordinates { get; init; }
    public IReadOnlyList<(char First, char Second)>? PhoneticPairs { get; init; }
    public IReadOnlySet<char>? Vowels { get; init; }
    public IReadOnlyDictionary<char, float>? InsertionCostOverrides { get; init; }
    public IReadOnlyDictionary<char, float>? DeletionCostOverrides { get; init; }

    public float MaxKeyboardDistance { get; init; } = 10.5f;
    public float PhoneticPairCost { get; init; } = 0.20f;
    public float MinKeyboardSubstitutionCost { get; init; } = 0.15f;
    public float KeyboardDistanceWeight { get; init; } = 0.85f;
    public float DefaultUnknownCharSubstitutionCost { get; init; } = 1.00f;
    public float VowelInsertionCost { get; init; } = 0.70f;
    public float ConsonantInsertionCost { get; init; } = 0.95f;
    public float DefaultDeletionCost { get; init; } = 0.95f;
    public float StartPositionMultiplier { get; init; } = 1.20f;
    public float EndPositionMultiplier { get; init; } = 0.80f;
    public int EndPositionWindowLength { get; init; } = 2;
}
