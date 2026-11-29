namespace Pero.Formats.Ngrams;

public static class NgramFormatConstants
{
    public const uint MagicNumber = 0x4E47524Du; // "NGRM"
    public const ushort FormatVersion = 2;
    public const int LanguageTagFieldBytes = 16;
    public const int BucketCount = 65_537; // 2^16 + sentinel

    // 4 (Magic) + 2 (Version) + 16 (Language) + 4 (BigramCount) + 4 (TrigramCount) + 4 (PayloadCrc32)
    public const int HeaderSizeBytes = 34;

    public const double DefaultMaxLogCount = 16.11;
}
