using Pero.Core.Document;
using Pero.Core.Pipeline;

namespace Pero.Engine.Spelling.Classification;

/// <summary>
/// Single-pass O(L) zero-allocation Tier-0 structural signal classifier guiding fast-path typo routing.
/// </summary>
public sealed class TypoSignalClassifier
{
    private readonly TypoSignalClassifierProfile _profile;

    public TypoSignalClassifier(TypoSignalClassifierProfile? profile = null) =>
        _profile = profile ?? TypoSignalClassifierProfile.Empty;

    public TypoSignalProfile Classify(ReadOnlySpan<char> normalizedWord, TokenTraits tokenTraits = TokenTraits.None)
    {
        int len = normalizedWord.Length;
        if (len == 0)
            return new TypoSignalProfile(TypoSignalFlags.None, 0, 0, 0);

        TypoSignalFlags flags = TypoSignalFlags.None;
        if ((tokenTraits & TokenTraits.InvertedCase) != 0)
            flags |= TypoSignalFlags.HasInvertedCase;
        if ((tokenTraits & TokenTraits.ContainsApostrophe) != 0)
            flags |= TypoSignalFlags.HasApostrophe;
        if ((tokenTraits & TokenTraits.ContainsHyphen) != 0)
            flags |= TypoSignalFlags.HasHyphen;
        if ((tokenTraits & TokenTraits.ContainsRussianOnlyCyrillic) != 0)
            flags |= TypoSignalFlags.HasRussianOnlyCyrillic;

        int maxRun = 1;
        int currentRun = 1;
        int multiRuns = 0;

        for (int i = 0; i < len; i++)
        {
            char c = normalizedWord[i];
            if (c is '\'' or '’' or 'ʼ')
                flags |= TypoSignalFlags.HasApostrophe;
            else if (c == '-')
                flags |= TypoSignalFlags.HasHyphen;

            if (_profile.ForeignScriptChars is not null && _profile.ForeignScriptChars.Contains(c))
                flags |= TypoSignalFlags.HasRussianOnlyCyrillic;

            if (i > 0)
            {
                char prev = normalizedWord[i - 1];
                if (c == prev)
                {
                    currentRun++;
                    if (currentRun > maxRun)
                        maxRun = currentRun;
                }
                else
                {
                    if (currentRun >= 2)
                        multiRuns++;

                    currentRun = 1;
                }

                if (_profile.ApostropheClusterLeadChars is not null &&
                    _profile.ApostropheClusterFollowChars is not null &&
                    _profile.ApostropheClusterLeadChars.Contains(prev) &&
                    _profile.ApostropheClusterFollowChars.Contains(c))
                {
                    flags |= TypoSignalFlags.HasLabialIotatedCluster;
                }

                if (_profile.RuleOfNineLeadChars is not null &&
                    _profile.RuleOfNineFollowChars is not null &&
                    _profile.RuleOfNineLeadChars.Contains(prev) &&
                    _profile.RuleOfNineFollowChars.Contains(c))
                {
                    flags |= TypoSignalFlags.HasRuleOfNineCluster;
                }

                if (i >= 3 && c == normalizedWord[i - 2] && prev == normalizedWord[i - 3])
                    flags |= TypoSignalFlags.HasRepeatedSyllable;
            }
        }

        if (currentRun >= 2)
            multiRuns++;

        if (maxRun >= 3)
            flags |= TypoSignalFlags.HasElongationRun3Plus;
        else if (maxRun == 2)
            flags |= TypoSignalFlags.HasDoubleCharRun;

        if (len >= 4)
        {
            if (_profile.LeftEdgeNoiseChars is not null && _profile.LeftEdgeNoiseChars.Contains(normalizedWord[0]))
                flags |= TypoSignalFlags.HasLeftEdgeNoiseCandidate;

            if (_profile.RightEdgeNoiseChars is not null && _profile.RightEdgeNoiseChars.Contains(normalizedWord[^1]))
                flags |= TypoSignalFlags.HasRightEdgeNoiseCandidate;
        }

        return new TypoSignalProfile(flags, len, maxRun, multiRuns);
    }
}
