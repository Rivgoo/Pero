namespace Pero.Core.Pipeline;

/// <summary>
/// Pre-classification structural bitmask extracted in a single O(L) pass prior to spell-check routing.
/// </summary>
[Flags]
public enum TypoSignalFlags
{
    None = 0,
    HasElongationRun3Plus = 1 << 0,
    HasDoubleCharRun = 1 << 1,
    HasRussianOnlyCyrillic = 1 << 2,
    HasMappedHomoglyph = 1 << 3,
    HasNonNativeChar = 1 << 4,
    HasRepeatedSyllable = 1 << 5,
    HasLabialIotatedCluster = 1 << 6,
    HasRuleOfNineCluster = 1 << 7,
    HasSimplificationCluster = 1 << 8,
    HasLeftEdgeNoiseCandidate = 1 << 9,
    HasRightEdgeNoiseCandidate = 1 << 10,
    HasApostrophe = 1 << 11,
    HasHyphen = 1 << 12,
    HasInvertedCase = 1 << 13,
    HasStickyShiftCase = 1 << 14
}
