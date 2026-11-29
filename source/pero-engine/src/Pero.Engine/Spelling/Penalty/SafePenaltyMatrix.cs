using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Guards;
using Pero.Core.Common.Results;

namespace Pero.Engine.Spelling.Penalty;

/// <summary>
/// Bounds-safe, precomputed character substitution and weighted edit cost matrix.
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

        _subCosts = PrecomputeMatrix(definition, Alphabet);
    }

    public IReadOnlyList<char> Alphabet { get; }

    public static Result<SafePenaltyMatrix> Create(PenaltyMatrixDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        if (definition.Alphabet.Count == 0)
            return Error.Validation("PenaltyMatrix.EmptyAlphabet", "Penalty matrix alphabet cannot be empty.");

        if (!IsValidPositiveFinite(definition.MaxKeyboardDistance) ||
            !IsValidNonNegativeFinite(definition.PhoneticPairCost) ||
            !IsValidNonNegativeFinite(definition.MinKeyboardSubstitutionCost) ||
            !IsValidNonNegativeFinite(definition.KeyboardDistanceWeight) ||
            !IsValidNonNegativeFinite(definition.DefaultUnknownCharSubstitutionCost) ||
            !IsValidNonNegativeFinite(definition.VowelInsertionCost) ||
            !IsValidNonNegativeFinite(definition.ConsonantInsertionCost) ||
            !IsValidNonNegativeFinite(definition.DefaultDeletionCost) ||
            !IsValidPositiveFinite(definition.StartPositionMultiplier) ||
            !IsValidPositiveFinite(definition.EndPositionMultiplier) ||
            definition.EndPositionWindowLength < 0)
        {
            return Error.Validation("PenaltyMatrix.InvalidWeights", "Penalty matrix contains invalid or non-finite numeric weights.");
        }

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

        var phoneticSet = new HashSet<(char, char)>();
        if (definition.PhoneticPairs is not null)
        {
            foreach ((char a, char b) in definition.PhoneticPairs)
            {
                phoneticSet.Add((a, b));
                phoneticSet.Add((b, a));
            }
        }

        IReadOnlyDictionary<char, (float X, float Y)>? coords = definition.KeyboardCoordinates;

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

                if (phoneticSet.Contains((expected, actual)))
                {
                    costs[(i * size) + j] = definition.PhoneticPairCost;
                    continue;
                }

                if (coords is not null &&
                    coords.TryGetValue(expected, out (float X, float Y) p1) &&
                    coords.TryGetValue(actual, out (float X, float Y) p2))
                {
                    float dx = p1.X - p2.X;
                    float dy = p1.Y - p2.Y;
                    float distance = MathF.Sqrt((dx * dx) + (dy * dy));
                    float normalized = Math.Clamp(distance / definition.MaxKeyboardDistance, 0f, 1f);
                    costs[(i * size) + j] = definition.MinKeyboardSubstitutionCost + (definition.KeyboardDistanceWeight * normalized);
                }
                else
                {
                    costs[(i * size) + j] = definition.DefaultUnknownCharSubstitutionCost;
                }
            }
        }

        return costs;
    }

    private static bool IsValidPositiveFinite(float value) => float.IsFinite(value) && value > 0f;

    private static bool IsValidNonNegativeFinite(float value) => float.IsFinite(value) && value >= 0f;
}
