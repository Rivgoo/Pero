namespace Pero.Engine.Incremental;

/// <summary>
/// Deterministic UTF-16 FNV-1a checksums shared across incremental chunk caches and delta validation.
/// Produces platform-independent values identical to JavaScript UTF-16 code-unit iteration.
/// </summary>
internal static class Fnv1aHash
{
    private const uint OffsetBasis32 = 2166136261u;
    private const uint Prime32 = 16777619u;

    private const ulong OffsetBasis64 = 14695981039346656037UL;
    private const ulong Prime64 = 1099511628211UL;

    public static uint Compute32(ReadOnlySpan<char> text)
    {
        uint hash = OffsetBasis32;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            hash ^= (byte)(c & 0xFF);
            hash *= Prime32;
            hash ^= (byte)(c >> 8);
            hash *= Prime32;
        }

        return hash;
    }

    public static ulong Compute64(ReadOnlySpan<char> text)
    {
        ulong hash = OffsetBasis64;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            hash ^= (byte)(c & 0xFF);
            hash *= Prime64;
            hash ^= (byte)(c >> 8);
            hash *= Prime64;
        }

        return hash;
    }

    public static ulong Combine64(ulong seed, ulong value)
    {
        unchecked
        {
            seed ^= value + 0x9E3779B97F4A7C15UL + (seed << 6) + (seed >> 2);
            return seed;
        }
    }
}
