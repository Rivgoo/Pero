using System.Runtime.CompilerServices;
using Pero.Formats.Hashing;

namespace Pero.Formats.Anagrams;

/// <summary>
/// Canonical sorted-character multiset 48-bit signature hasher shared identically between
/// <c>Pero.Tools.Compiler</c> and <c>Pero.Engine</c>.
/// </summary>
public static class AnagramSignatureHasher
{
    public const ulong FingerprintMask48 = 0x0000FFFFFFFFFFFFUL;
    public const int MaxStackWordLength = 64;

    public static ulong ComputeFromWord(ReadOnlySpan<char> word)
    {
        if (word.IsEmpty)
            return 0UL;

        if (word.Length <= MaxStackWordLength)
        {
            Span<char> sorted = stackalloc char[word.Length];
            word.CopyTo(sorted);
            SortCharacters(sorted);
            return ComputeFromSorted(sorted);
        }

        char[] heap = word.ToArray();
        SortCharacters(heap);
        return ComputeFromSorted(heap);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong ComputeFromSorted(ReadOnlySpan<char> sortedChars) =>
        sortedChars.IsEmpty ? 0UL : MurmurHash3.Hash(sortedChars) & FingerprintMask48;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (int Bucket, uint Suffix32) SplitFingerprint(ulong hash48)
    {
        ulong masked = hash48 & FingerprintMask48;
        int bucket = (int)(masked >> 32);
        uint suffix32 = (uint)(masked & 0xFFFFFFFFUL);
        return (bucket, suffix32);
    }

    /// <summary>
    /// Deterministic zero-allocation in-place insertion sort optimal for lexical word lengths.
    /// </summary>
    public static void SortCharacters(Span<char> chars)
    {
        for (int i = 1; i < chars.Length; i++)
        {
            char key = chars[i];
            int j = i - 1;
            while (j >= 0 && chars[j] > key)
            {
                chars[j + 1] = chars[j];
                j--;
            }

            chars[j + 1] = key;
        }
    }
}
