using Pero.Engine.Spelling.Kinematics;

namespace Pero.Engine.Spelling.Penalty;

/// <summary>
/// Declarative data model describing a language's canonical alphabet, keyboard geometry,
/// anisotropic finger biomechanics, phonetic confusables, cross-OS diacritic pairs, and weighted edit penalties.
/// </summary>
public sealed record PenaltyMatrixDefinition
{
    public required IReadOnlyList<char> Alphabet { get; init; }
    public IReadOnlyDictionary<char, char>? CharAliases { get; init; }
    public IReadOnlyDictionary<char, (float X, float Y)>? KeyboardCoordinates { get; init; }
    public IReadOnlyDictionary<char, KeyboardKeyGeometry>? KeyGeometries { get; init; }
    public IReadOnlyList<(char First, char Second)>? PhoneticPairs { get; init; }
    public IReadOnlyList<(char First, char Second)>? CrossOsDiacriticPairs { get; init; }
    public IReadOnlySet<char>? Vowels { get; init; }
    public IReadOnlyDictionary<char, float>? InsertionCostOverrides { get; init; }
    public IReadOnlyDictionary<char, float>? DeletionCostOverrides { get; init; }

    public float MaxKeyboardDistance { get; init; } = 10.5f;
    public float PhoneticPairCost { get; init; } = 0.20f;
    public float CrossOsDiacriticPairCost { get; init; } = 0.14f;
    public float MinKeyboardSubstitutionCost { get; init; } = 0.15f;
    public float KeyboardDistanceWeight { get; init; } = 0.85f;
    public float NonNeighborSubstitutionPenalty { get; init; } = 0f;
    public float DefaultUnknownCharSubstitutionCost { get; init; } = 1.00f;
    public float VowelInsertionCost { get; init; } = 0.70f;
    public float ConsonantInsertionCost { get; init; } = 0.95f;
    public float DefaultDeletionCost { get; init; } = 0.95f;
    public float StartPositionMultiplier { get; init; } = 1.20f;
    public float EndPositionMultiplier { get; init; } = 0.80f;
    public int EndPositionWindowLength { get; init; } = 2;

    public float AnisotropicSigmaX { get; init; } = 1.0f;
    public float AnisotropicSigmaY { get; init; } = 1.25f;
    public float SameFingerMultiplier { get; init; } = 0.85f;
    public float SameHandMultiplier { get; init; } = 0.95f;
    public float CrossHandMultiplier { get; init; } = 1.10f;
    public float MirrorHandSubstitutionCost { get; init; } = 0.45f;
    public float NeighborRadius { get; init; } = 1.38f;
}
