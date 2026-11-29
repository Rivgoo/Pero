namespace Pero.Formats.Dictionary;

public static class FstFormatConstants
{
    public const uint MagicNumber = 0x5045524Fu; // "PERO"
    public const ushort FormatVersion = 2;
    public const int LanguageTagFieldBytes = 16;

    // 4 (Magic) + 2 (Version) + 16 (Language) + 8 * 4 (Counts/Sizes) + 4 (PayloadCrc32)
    public const int HeaderSizeBytes = 58;

    public const int ForwardArcStrideBytes = 6; // uint16 char + uint32 offset
    public const int LemmaArcStrideBytes = 6;   // uint16 char + uint32 offset

    public const int MaxRulesCount = ushort.MaxValue;
    public const int MaxReverseRulesCount = ushort.MaxValue;
    public const int MaxParadigmsCount = ushort.MaxValue;
    public const int MaxSuffixLength = byte.MaxValue;
    public const int MaxCutLength = byte.MaxValue;
    public const int MaxNodeArcCount = byte.MaxValue;
}
