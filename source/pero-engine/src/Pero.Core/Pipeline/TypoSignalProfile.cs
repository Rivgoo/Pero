using Pero.Core.Common.Guards;

namespace Pero.Core.Pipeline;

/// <summary>
/// Immutable O(L) structural fingerprint summarizing mechanical, elongation, and orthographic signals on a token.
/// </summary>
public readonly record struct TypoSignalProfile
{
    public TypoSignalProfile(
        TypoSignalFlags flags,
        int length,
        int maxRunLength,
        int runsOfLengthTwoOrMore)
    {
        Guard.NonNegative(length);
        Guard.NonNegative(maxRunLength);
        Guard.NonNegative(runsOfLengthTwoOrMore);

        Flags = flags;
        Length = length;
        MaxRunLength = maxRunLength;
        RunsOfLengthTwoOrMore = runsOfLengthTwoOrMore;
    }

    public TypoSignalFlags Flags { get; }
    public int Length { get; }
    public int MaxRunLength { get; }
    public int RunsOfLengthTwoOrMore { get; }

    public bool HasSignal(TypoSignalFlags signal) => (Flags & signal) == signal;
}
