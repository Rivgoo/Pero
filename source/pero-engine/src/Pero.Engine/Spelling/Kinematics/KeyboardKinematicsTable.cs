using System.Runtime.CompilerServices;

namespace Pero.Engine.Spelling.Kinematics;

/// <summary>
/// Precomputed O(1) biomechanical lookup tables (hand parity bitmask, physical neighbor bitmasks,
/// finger IDs, +/-1 column &amp; row shift maps, collinear glide-path geometry, and 2D trajectory MSD).
/// Zero heap allocations on every hot-path query.
/// </summary>
public sealed class KeyboardKinematicsTable
{
    private const int MaxBitmaskAlphabet = 64;
    private const float MaxSquaredKeyDistance = 100.0f;

    private readonly ulong _rightHandMask;
    private readonly ulong[] _neighborMasks;
    private readonly byte[] _fingerIds;
    private readonly float[] _posX;
    private readonly float[] _posY;
    private readonly bool[] _hasCoord;
    private readonly sbyte[] _shiftLeft;
    private readonly sbyte[] _shiftRight;
    private readonly sbyte[] _shiftUp;
    private readonly sbyte[] _shiftDown;

    internal KeyboardKinematicsTable(
        bool hasBiomechanics,
        ulong rightHandMask,
        ulong[] neighborMasks,
        byte[] fingerIds,
        float[] posX,
        float[] posY,
        bool[] hasCoord,
        sbyte[] shiftLeft,
        sbyte[] shiftRight,
        sbyte[] shiftUp,
        sbyte[] shiftDown)
    {
        HasBiomechanics = hasBiomechanics;
        _rightHandMask = rightHandMask;
        _neighborMasks = neighborMasks;
        _fingerIds = fingerIds;
        _posX = posX;
        _posY = posY;
        _hasCoord = hasCoord;
        _shiftLeft = shiftLeft;
        _shiftRight = shiftRight;
        _shiftUp = shiftUp;
        _shiftDown = shiftDown;
    }

    public static KeyboardKinematicsTable Empty { get; } = new(
        hasBiomechanics: false,
        rightHandMask: 0UL,
        neighborMasks: [],
        fingerIds: [],
        posX: [],
        posY: [],
        hasCoord: [],
        shiftLeft: [],
        shiftRight: [],
        shiftUp: [],
        shiftDown: []);

    public bool HasBiomechanics { get; }
    public int AlphabetSize => _fingerIds.Length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsCrossHand(int idxA, int idxB)
    {
        if (!HasBiomechanics || (uint)idxA >= MaxBitmaskAlphabet || (uint)idxB >= MaxBitmaskAlphabet)
            return false;

        if ((uint)idxA >= (uint)_hasCoord.Length || (uint)idxB >= (uint)_hasCoord.Length)
            return false;

        return _hasCoord[idxA] &&
               _hasCoord[idxB] &&
               (((_rightHandMask >> idxA) ^ (_rightHandMask >> idxB)) & 1UL) != 0UL;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsRightHand(int idx) =>
        HasBiomechanics &&
        (uint)idx < MaxBitmaskAlphabet &&
        (uint)idx < (uint)_hasCoord.Length &&
        _hasCoord[idx] &&
        ((_rightHandMask >> idx) & 1UL) != 0UL;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsPhysicalNeighbor(int idxA, int idxB)
    {
        if ((uint)idxA >= (uint)_neighborMasks.Length || (uint)idxB >= MaxBitmaskAlphabet)
            return false;

        return (_neighborMasks[idxA] & (1UL << idxB)) != 0UL;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsSameFinger(int idxA, int idxB) =>
        HasBiomechanics &&
        (uint)idxA < (uint)_fingerIds.Length &&
        (uint)idxB < (uint)_fingerIds.Length &&
        _fingerIds[idxA] != KeyboardKeyGeometry.UnassignedFinger &&
        _fingerIds[idxA] == _fingerIds[idxB];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetShiftLeft(int idx) => (uint)idx < (uint)_shiftLeft.Length ? _shiftLeft[idx] : -1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetShiftRight(int idx) => (uint)idx < (uint)_shiftRight.Length ? _shiftRight[idx] : -1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetShiftUp(int idx) => (uint)idx < (uint)_shiftUp.Length ? _shiftUp[idx] : -1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetShiftDown(int idx) => (uint)idx < (uint)_shiftDown.Length ? _shiftDown[idx] : -1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetCoordinate(int idx, out float x, out float y)
    {
        if (HasValidCoord(idx))
        {
            x = _posX[idx];
            y = _posY[idx];
            return true;
        }

        x = 0f;
        y = 0f;
        return false;
    }

    /// <summary>
    /// Determines whether <paramref name="midIdx"/> lies closely along the straight 2D glide segment
    /// between <paramref name="prevIdx"/> and <paramref name="nextIdx"/> (mobile swipe artifact, TYP-K10).
    /// </summary>
    public bool IsCollinearGlideArtifact(int prevIdx, int midIdx, int nextIdx, float maxPerpDistance = 0.65f)
    {
        if (prevIdx == midIdx || midIdx == nextIdx ||
            !HasValidCoord(prevIdx) || !HasValidCoord(midIdx) || !HasValidCoord(nextIdx))
        {
            return false;
        }

        float ux = _posX[nextIdx] - _posX[prevIdx];
        float uy = _posY[nextIdx] - _posY[prevIdx];
        float lenSq = (ux * ux) + (uy * uy);
        if (lenSq < 0.25f)
            return false;

        float vx = _posX[midIdx] - _posX[prevIdx];
        float vy = _posY[midIdx] - _posY[prevIdx];
        float t = ((vx * ux) + (vy * uy)) / lenSq;
        if (t <= 0.05f || t >= 0.95f)
            return false;

        float projX = _posX[prevIdx] + (t * ux);
        float projY = _posY[prevIdx] + (t * uy);
        float dx = _posX[midIdx] - projX;
        float dy = _posY[midIdx] - projY;

        return ((dx * dx) + (dy * dy)) <= (maxPerpDistance * maxPerpDistance);
    }

    public float ComputeNormalizedTrajectoryMsd(ReadOnlySpan<int> typedIndices, ReadOnlySpan<int> candidateIndices)
    {
        int len = Math.Min(typedIndices.Length, candidateIndices.Length);
        if (len == 0)
            return 0f;

        float sumSq = 0f;
        int counted = 0;

        for (int i = 0; i < len; i++)
        {
            int a = typedIndices[i];
            int b = candidateIndices[i];
            if (a == b || !HasValidCoord(a) || !HasValidCoord(b))
                continue;

            float dx = _posX[a] - _posX[b];
            float dy = _posY[a] - _posY[b];
            sumSq += Math.Min(MaxSquaredKeyDistance, (dx * dx) + (dy * dy));
            counted++;
        }

        return counted == 0 ? 0f : Math.Clamp(sumSq / (len * MaxSquaredKeyDistance), 0f, 1f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool HasValidCoord(int idx) =>
        (uint)idx < (uint)_hasCoord.Length && _hasCoord[idx];

    internal static KeyboardKinematicsTable Build(
        IReadOnlyList<char> alphabet,
        IReadOnlyDictionary<char, (float X, float Y)>? coordinates,
        IReadOnlyDictionary<char, KeyboardKeyGeometry>? geometries,
        float neighborRadius)
    {
        int size = alphabet.Count;
        if (size == 0)
            return Empty;

        bool hasGeometries = geometries is { Count: > 0 };
        bool hasCoords = coordinates is { Count: > 0 };
        if (!hasGeometries && !hasCoords)
            return Empty;

        ulong rightHandMask = 0UL;
        ulong[] neighborMasks = new ulong[size];
        byte[] fingerIds = new byte[size];
        float[] posX = new float[size];
        float[] posY = new float[size];
        bool[] hasCoord = new bool[size];
        sbyte[] shiftLeft = new sbyte[size];
        sbyte[] shiftRight = new sbyte[size];
        sbyte[] shiftUp = new sbyte[size];
        sbyte[] shiftDown = new sbyte[size];

        Array.Fill(fingerIds, KeyboardKeyGeometry.UnassignedFinger);
        Array.Fill(shiftLeft, (sbyte)-1);
        Array.Fill(shiftRight, (sbyte)-1);
        Array.Fill(shiftUp, (sbyte)-1);
        Array.Fill(shiftDown, (sbyte)-1);

        for (int i = 0; i < size; i++)
        {
            char ch = alphabet[i];
            if (hasGeometries && geometries!.TryGetValue(ch, out KeyboardKeyGeometry geo))
            {
                posX[i] = geo.X;
                posY[i] = geo.Y;
                hasCoord[i] = true;
                fingerIds[i] = geo.FingerId;
                if (geo.IsRightHand && i < MaxBitmaskAlphabet)
                    rightHandMask |= 1UL << i;
            }
            else if (hasCoords && coordinates!.TryGetValue(ch, out (float X, float Y) coord))
            {
                posX[i] = coord.X;
                posY[i] = coord.Y;
                hasCoord[i] = true;
            }
        }

        float radiusSq = neighborRadius * neighborRadius;

        for (int i = 0; i < size; i++)
        {
            if (!hasCoord[i])
                continue;

            float bestUpDx = float.MaxValue;
            float bestDownDx = float.MaxValue;
            float bestLeftDx = float.MaxValue;
            float bestRightDx = float.MaxValue;

            for (int j = 0; j < size; j++)
            {
                if (i == j || !hasCoord[j])
                    continue;

                float dx = posX[j] - posX[i];
                float dy = posY[j] - posY[i];
                float distSq = (dx * dx) + (dy * dy);

                if (distSq <= radiusSq && j < MaxBitmaskAlphabet)
                    neighborMasks[i] |= 1UL << j;

                if (j <= sbyte.MaxValue)
                {
                    if (MathF.Abs(dy) <= 0.25f)
                    {
                        if (dx is >= -1.35f and <= -0.60f && MathF.Abs(dx) < bestLeftDx)
                        {
                            bestLeftDx = MathF.Abs(dx);
                            shiftLeft[i] = (sbyte)j;
                        }
                        else if (dx is >= 0.60f and <= 1.35f && dx < bestRightDx)
                        {
                            bestRightDx = dx;
                            shiftRight[i] = (sbyte)j;
                        }
                    }
                    else if (dy is >= -1.25f and <= -0.75f && MathF.Abs(dx) <= 0.60f && MathF.Abs(dx) < bestUpDx)
                    {
                        bestUpDx = MathF.Abs(dx);
                        shiftUp[i] = (sbyte)j;
                    }
                    else if (dy is >= 0.75f and <= 1.25f && MathF.Abs(dx) <= 0.60f && MathF.Abs(dx) < bestDownDx)
                    {
                        bestDownDx = MathF.Abs(dx);
                        shiftDown[i] = (sbyte)j;
                    }
                }
            }
        }

        return new KeyboardKinematicsTable(
            hasGeometries,
            rightHandMask,
            neighborMasks,
            fingerIds,
            posX,
            posY,
            hasCoord,
            shiftLeft,
            shiftRight,
            shiftUp,
            shiftDown);
    }
}
