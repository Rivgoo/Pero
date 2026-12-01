namespace Pero.Core.Document;

[Flags]
public enum TokenTraits
{
    None = 0,
    AdjacentToPrevious = 1 << 0,
    AdjacentToNext = 1 << 1,
    StartsUpper = 1 << 2,
    AllUpper = 1 << 3,
    AllLower = 1 << 4,
    MixedCase = 1 << 5,
    InvertedCase = 1 << 6,
    ContainsCyrillic = 1 << 7,
    ContainsLatin = 1 << 8,
    ContainsDigits = 1 << 9,
    ContainsApostrophe = 1 << 10,
    ContainsHyphen = 1 << 11,
    ContainsStressMark = 1 << 12,
    ContainsRussianOnlyCyrillic = 1 << 13
}
