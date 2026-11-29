using System.Runtime.CompilerServices;

namespace Pero.Formats.Hashing;

/// <summary>
/// Canonical N-gram fingerprint generator shared by both <c>Pero.Tools.Compiler</c> and <c>Pero.Engine</c>.
/// Preserves full 64-bit intermediate state mixing prior to final 48-bit truncation to eliminate bucket-shift collisions.
/// </summary>
public static class NgramHasher
{
    public const ulong FingerprintMask48 = 0x0000FFFFFFFFFFFFUL;
    private const ulong GoldenRatioMix = 0x9E3779B97F4A7C15UL;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Mix64(ulong seed, ulong value) =>
        seed ^ (value + GoldenRatioMix + (seed << 6) + (seed >> 2));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong HashBigram(ulong word1Hash, ulong word2Hash) =>
        Mix64(word1Hash, word2Hash) & FingerprintMask48;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong HashTrigram(ulong word1Hash, ulong word2Hash, ulong word3Hash) =>
        Mix64(Mix64(word1Hash, word2Hash), word3Hash) & FingerprintMask48;

    public static ulong HashBigram(ReadOnlySpan<char> word1, ReadOnlySpan<char> word2) =>
        HashBigram(MurmurHash3.Hash(word1), MurmurHash3.Hash(word2));

    public static ulong HashTrigram(ReadOnlySpan<char> word1, ReadOnlySpan<char> word2, ReadOnlySpan<char> word3) =>
        HashTrigram(MurmurHash3.Hash(word1), MurmurHash3.Hash(word2), MurmurHash3.Hash(word3));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (int Bucket, uint Suffix32) SplitFingerprint(ulong hash48)
    {
        ulong masked = hash48 & FingerprintMask48;
        int bucket = (int)(masked >> 32);
        uint suffix32 = (uint)(masked & 0xFFFFFFFFUL);
        return (bucket, suffix32);
    }
}
