using System.Buffers;

namespace Pero.Engine.Spelling.Classification;

/// <summary>
/// Language-configurable character sets driving zero-allocation Tier-0 structural signal fingerprinting.
/// </summary>
public sealed class TypoSignalClassifierProfile
{
    public static TypoSignalClassifierProfile Empty { get; } = new();

    public SearchValues<char>? ForeignScriptChars { get; init; }
    public SearchValues<char>? LeftEdgeNoiseChars { get; init; }
    public SearchValues<char>? RightEdgeNoiseChars { get; init; }
    public SearchValues<char>? ApostropheClusterLeadChars { get; init; }
    public SearchValues<char>? ApostropheClusterFollowChars { get; init; }
    public SearchValues<char>? RuleOfNineLeadChars { get; init; }
    public SearchValues<char>? RuleOfNineFollowChars { get; init; }
}
