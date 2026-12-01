using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Engine.Spelling.Kinematics;

namespace Pero.Engine.Spelling.Penalty;

/// <summary>
/// Bounds-safe, precomputed character substitution and anisotropic biomechanical cost matrix.
/// Derives its character index mapping directly from the canonical alphabet array, making
/// index desynchronization and out-of-bounds reads structurally impossible.
/// </summary>
public sealed class SafePenaltyMatrix
{
    private const int MaxDenseLookupSpan = 4096;

    private readonly PenaltyMatrixDefinition _definition;
    private readonly float[] _subCosts;
    private readonly int _alphabetSize;
    private readonly short[]? _denseCharToIndex;
    private readonly int _denseMinChar;
    private readonly FrozenDictionary<char, int>? _sparseCharToIndex;
    private readonly FrozenDictionary<char, char> _aliases;
    private readonly FrozenDictionary<char, float> _insertionOverrides;
    private readonly FrozenDictionary<char, float> _deletionOverrides;
    private readonly FrozenSet<char> _vowels;

    private SafePenaltyMatrix(
        PenaltyMatrixDefinition definition,
        short[]? denseCharToIndex,
        int denseMinChar,
        FrozenDictionary<char, int>? sparseCharToIndex,
        FrozenDictionary<char, char> aliases)
    {
        _definition = definition;
        Alphabet = [.. definition.Alphabet];
        _alphabetSize = Alphabet.Count;
        _denseCharToIndex = denseCharToIndex;
        _denseMinChar = denseMinChar;
        _sparseCharToIndex = sparseCharToIndex;
        _aliases = aliases;
        _insertionOverrides = definition.InsertionCostOverrides?.ToFrozenDictionary() ?? FrozenDictionary<char, float>.Empty;
        _deletionOverrides = definition.DeletionCostOverrides?.ToFrozenDictionary() ?? FrozenDictionary<char, float>.Empty;
        _vowels = definition.Vowels?.ToFrozenSet() ?? FrozenSet<char>.Empty;

        Kinematics = KeyboardKinematicsTable.Build(
            Alphabet,
            definition.KeyboardCoordinates,
            definition.KeyGeometries,
            definition.NeighborRadius);

        _subCosts = PrecomputeMatrix(definition, Alphabet);
    }

    public IReadOnlyList<char> Alphabet { get; }
    public KeyboardKinematicsTable Kinematics { get; }

    public static Result<SafePenaltyMatrix> Create(PenaltyMatrixDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        if (definition.Alphabet.Count == 0)
            return Error.Validation("PenaltyMatrix.EmptyAlphabet", "Penalty matrix alphabet cannot be empty.");

        if (!ValidateWeights(definition))
            return Error.Validation("PenaltyMatrix.InvalidWeights", "Penalty matrix contains invalid or non-finite numeric weights.");

        var canonicalMap = new Dictionary<char, int>(definition.Alphabet.Count);
        int minChar = int.MaxValue;
        int maxChar = int.MinValue;

        for (int i = 0; i < definition.Alphabet.Count; i++)
        {
            char c = definition.Alphabet[i];
            if (!canonicalMap.TryAdd(c, i))
            {
                return Error.Validation(
                    "PenaltyMatrix.DuplicateAlphabetChar",
                    "Alphabet contains duplicate character '{0}'.",
                    c);
            }

            if (c < minChar)
                minChar = c;
            if (c > maxChar)
                maxChar = c;
        }

        var aliases = definition.CharAliases is not null
            ? new Dictionary<char, char>(definition.CharAliases)
            : [];

        foreach ((char alias, char target) in aliases)
        {
            if (!canonicalMap.TryGetValue(target, out int targetIndex))
            {
                return Error.Validation(
                    "PenaltyMatrix.InvalidAliasTarget",
                    "Alias '{0}' maps to '{1}' which is not present in the canonical alphabet.",
                    alias,
                    target);
            }

            if (canonicalMap.ContainsKey(alias))
            {
                return Error.Validation(
                    "PenaltyMatrix.AliasShadowsAlphabet",
                    "Alias character '{0}' duplicates a canonical alphabet entry.",
                    alias);
            }

            canonicalMap[alias] = targetIndex;
            if (alias < minChar)
                minChar = alias;
            if (alias > maxChar)
                maxChar = alias;
        }

        short[]? denseTable = null;
        FrozenDictionary<char, int>? sparseTable = null;
        int span = maxChar - minChar + 1;

        if (span <= MaxDenseLookupSpan)
        {
            denseTable = new short[span];
            Array.Fill(denseTable, (short)-1);
            foreach ((char key, int index) in canonicalMap)
                denseTable[key - minChar] = checked((short)index);
        }
        else
        {
            sparseTable = canonicalMap.ToFrozenDictionary();
        }

        return Result<SafePenaltyMatrix>.Ok(new SafePenaltyMatrix(
            definition,
            denseTable,
            minChar,
            sparseTable,
            aliases.ToFrozenDictionary()));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetSubstitutionCost(char expected, char actual)
    {
        if (expected == actual)
            return 0f;

        int i1 = MapCharToIndex(expected);
        int i2 = MapCharToIndex(actual);

        if ((uint)i1 >= (uint)_alphabetSize || (uint)i2 >= (uint)_alphabetSize)
            return _definition.DefaultUnknownCharSubstitutionCost;

        return i1 == i2 ? 0f : _subCosts[(i1 * _alphabetSize) + i2];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetInsertionCost(char c)
    {
        char canonical = Canonicalize(c);
        if (_insertionOverrides.TryGetValue(canonical, out float customCost))
            return customCost;

        return _vowels.Contains(canonical)
            ? _definition.VowelInsertionCost
            : _definition.ConsonantInsertionCost;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetDeletionCost(char c)
    {
        char canonical = Canonicalize(c);
        return _deletionOverrides.TryGetValue(canonical, out float customCost)
            ? customCost
            : _definition.DefaultDeletionCost;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetPositionalMultiplier(int currentIndex, int wordLength)
    {
        if (currentIndex == 0)
            return _definition.StartPositionMultiplier;

        if (_definition.EndPositionWindowLength > 0 &&
            wordLength > _definition.EndPositionWindowLength &&
            currentIndex >= wordLength - _definition.EndPositionWindowLength)
        {
            return _definition.EndPositionMultiplier;
        }

        return 1.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public char Canonicalize(char c) =>
        _aliases.TryGetValue(c, out char canonical) ? canonical : c;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetCharIndex(char c) => MapCharToIndex(c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsCrossHand(char a, char b) =>
        Kinematics.IsCrossHand(MapCharToIndex(a), MapCharToIndex(b));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsPhysicalNeighbor(char a, char b) =>
        Kinematics.IsPhysicalNeighbor(MapCharToIndex(a), MapCharToIndex(b));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsCollinearGlideArtifact(char prev, char mid, char next) =>
        Kinematics.IsCollinearGlideArtifact(MapCharToIndex(prev), MapCharToIndex(mid), MapCharToIndex(next));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int MapCharToIndex(char c)
    {
        if (_denseCharToIndex is not null)
        {
            int offset = c - _denseMinChar;
            return (uint)offset < (uint)_denseCharToIndex.Length ? _denseCharToIndex[offset] : -1;
        }

        return _sparseCharToIndex is not null && _sparseCharToIndex.TryGetValue(c, out int index) ? index : -1;
    }

    private static float[] PrecomputeMatrix(PenaltyMatrixDefinition definition, IReadOnlyList<char> alphabet)
    {
        int size = alphabet.Count;
        float[] costs = new float[size * size];

        var phoneticSet = BuildSymmetricPairSet(definition.PhoneticPairs);
        var crossOsSet = BuildSymmetricPairSet(definition.CrossOsDiacriticPairs);
        var mirrorSet = BuildMirrorPairSet(definition.KeyGeometries);

        IReadOnlyDictionary<char, KeyboardKeyGeometry>? geometries = definition.KeyGeometries;
        IReadOnlyDictionary<char, (float X, float Y)>? coords = definition.KeyboardCoordinates;
        float neighborRadiusSq = definition.NeighborRadius * definition.NeighborRadius;

        for (int i = 0; i < size; i++)
        {
            char expected = alphabet[i];
            for (int j = 0; j < size; j++)
            {
                char actual = alphabet[j];
                if (expected == actual)
                {
                    costs[(i * size) + j] = 0f;
                    continue;
                }

                float bestCost = float.PositiveInfinity;

                if (crossOsSet.Contains((expected, actual)))
                    bestCost = Math.Min(bestCost, definition.CrossOsDiacriticPairCost);

                if (phoneticSet.Contains((expected, actual)))
                    bestCost = Math.Min(bestCost, definition.PhoneticPairCost);

                if (mirrorSet.Contains((expected, actual)))
                    bestCost = Math.Min(bestCost, definition.MirrorHandSubstitutionCost);

                if (geometries is not null &&
                    geometries.TryGetValue(expected, out KeyboardKeyGeometry g1) &&
                    geometries.TryGetValue(actual, out KeyboardKeyGeometry g2))
                {
                    float rawDx = g1.X - g2.X;
                    float rawDy = g1.Y - g2.Y;
                    bool isPhysicalNeighbor = ((rawDx * rawDx) + (rawDy * rawDy)) <= neighborRadiusSq;

                    float dx = rawDx / definition.AnisotropicSigmaX;
                    float dy = rawDy / definition.AnisotropicSigmaY;
                    float gamma = ResolveBiomechanicalMultiplier(g1, g2, definition);
                    float distance = MathF.Sqrt((dx * dx) + (dy * dy)) * gamma;
                    float normalized = Math.Clamp(distance / definition.MaxKeyboardDistance, 0f, 1f);
                    float kbCost = definition.MinKeyboardSubstitutionCost + (definition.KeyboardDistanceWeight * normalized);
                    if (!isPhysicalNeighbor)
                        kbCost += definition.NonNeighborSubstitutionPenalty;

                    bestCost = Math.Min(bestCost, kbCost);
                }
                else if (coords is not null &&
                         coords.TryGetValue(expected, out (float X, float Y) p1) &&
                         coords.TryGetValue(actual, out (float X, float Y) p2))
                {
                    float dx = p1.X - p2.X;
                    float dy = p1.Y - p2.Y;
                    float distance = MathF.Sqrt((dx * dx) + (dy * dy));
                    float normalized = Math.Clamp(distance / definition.MaxKeyboardDistance, 0f, 1f);
                    float kbCost = definition.MinKeyboardSubstitutionCost + (definition.KeyboardDistanceWeight * normalized);
                    bestCost = Math.Min(bestCost, kbCost);
                }

                costs[(i * size) + j] = float.IsFinite(bestCost)
                    ? bestCost
                    : definition.DefaultUnknownCharSubstitutionCost;
            }
        }

        return costs;
    }

    private static float ResolveBiomechanicalMultiplier(
        KeyboardKeyGeometry g1,
        KeyboardKeyGeometry g2,
        PenaltyMatrixDefinition definition)
    {
        if (g1.FingerId != KeyboardKeyGeometry.UnassignedFinger && g1.FingerId == g2.FingerId)
            return definition.SameFingerMultiplier;

        return g1.IsRightHand == g2.IsRightHand
            ? definition.SameHandMultiplier
            : definition.CrossHandMultiplier;
    }

    private static HashSet<(char, char)> BuildSymmetricPairSet(IReadOnlyList<(char First, char Second)>? pairs)
    {
        var set = new HashSet<(char, char)>();
        if (pairs is null)
            return set;

        for (int i = 0; i < pairs.Count; i++)
        {
            (char a, char b) = pairs[i];
            set.Add((a, b));
            set.Add((b, a));
        }

        return set;
    }

    private static HashSet<(char, char)> BuildMirrorPairSet(IReadOnlyDictionary<char, KeyboardKeyGeometry>? geometries)
    {
        var set = new HashSet<(char, char)>();
        if (geometries is null)
            return set;

        foreach ((char ch, KeyboardKeyGeometry geo) in geometries)
        {
            if (geo.MirrorChar != '\0' && geo.MirrorChar != ch)
            {
                set.Add((ch, geo.MirrorChar));
                set.Add((geo.MirrorChar, ch));
            }
        }

        return set;
    }

    private static bool ValidateWeights(PenaltyMatrixDefinition definition) =>
        IsValidPositiveFinite(definition.MaxKeyboardDistance) &&
        IsValidNonNegativeFinite(definition.PhoneticPairCost) &&
        IsValidNonNegativeFinite(definition.CrossOsDiacriticPairCost) &&
        IsValidNonNegativeFinite(definition.MinKeyboardSubstitutionCost) &&
        IsValidNonNegativeFinite(definition.KeyboardDistanceWeight) &&
        IsValidNonNegativeFinite(definition.NonNeighborSubstitutionPenalty) &&
        IsValidNonNegativeFinite(definition.DefaultUnknownCharSubstitutionCost) &&
        IsValidNonNegativeFinite(definition.VowelInsertionCost) &&
        IsValidNonNegativeFinite(definition.ConsonantInsertionCost) &&
        IsValidNonNegativeFinite(definition.DefaultDeletionCost) &&
        IsValidPositiveFinite(definition.StartPositionMultiplier) &&
        IsValidPositiveFinite(definition.EndPositionMultiplier) &&
        definition.EndPositionWindowLength >= 0 &&
        IsValidPositiveFinite(definition.AnisotropicSigmaX) &&
        IsValidPositiveFinite(definition.AnisotropicSigmaY) &&
        IsValidPositiveFinite(definition.SameFingerMultiplier) &&
        IsValidPositiveFinite(definition.SameHandMultiplier) &&
        IsValidPositiveFinite(definition.CrossHandMultiplier) &&
        IsValidNonNegativeFinite(definition.MirrorHandSubstitutionCost) &&
        IsValidPositiveFinite(definition.NeighborRadius);

    private static bool IsValidPositiveFinite(float value) => float.IsFinite(value) && value > 0f;
    private static bool IsValidNonNegativeFinite(float value) => float.IsFinite(value) && value >= 0f;
}
