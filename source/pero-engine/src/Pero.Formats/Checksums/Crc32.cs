namespace Pero.Formats.Checksums;

/// <summary>
/// Standard IEEE 802.3 CRC-32 implementation (polynomial 0xEDB88320) for verifying binary asset payloads.
/// Supports both one-shot span computation and incremental streaming updates.
/// </summary>
public static class Crc32
{
    private const uint Polynomial = 0xEDB88320u;
    private const uint InitialSeed = 0xFFFFFFFFu;
    private static readonly uint[] _table = CreateLookupTable();

    public static uint Initialize() => InitialSeed;

    public static uint Update(uint currentCrc, ReadOnlySpan<byte> data)
    {
        uint crc = currentCrc;
        foreach (byte b in data)
            crc = _table[(crc ^ b) & 0xFF] ^ (crc >> 8);

        return crc;
    }

    public static uint Finalize(uint currentCrc) => ~currentCrc;

    public static uint Compute(ReadOnlySpan<byte> data) => Finalize(Update(Initialize(), data));

    private static uint[] CreateLookupTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint entry = i;
            for (int bit = 0; bit < 8; bit++)
                entry = (entry & 1u) != 0 ? Polynomial ^ (entry >> 1) : entry >> 1;

            table[i] = entry;
        }

        return table;
    }
}
