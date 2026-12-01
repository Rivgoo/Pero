namespace Pero.Formats.Anagrams;

/// <summary>
/// Wire-format constants for compressed Format v1 <c>.peroanagram</c> sorted-signature bucket tables.
/// </summary>
public static class AnagramFormatConstants
{
    public const uint MagicNumber = 0x414E474Du; // "ANGM"
    public const ushort FormatVersion = 1;
    public const int LanguageTagFieldBytes = 16;
    public const int BucketCount = 65_537; // 2^16 + sentinel

    // 4 (Magic) + 2 (Version) + 16 (Language) + 4 (EntryCount) + 4 (PayloadCrc32)
    public const int HeaderSizeBytes = 30;

    public const int DefaultMinWordLength = 5;
    public const int DefaultMaxWordLength = 24;
    public const int MaxIndexedFormUtf8Bytes = byte.MaxValue;
}
