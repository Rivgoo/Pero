using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Fuzzy;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Spelling.SymSpell;
using Pero.Formats.Hashing;

namespace Pero.Engine.Spelling.Resolvers;

public readonly record struct SegmentationContext(
    ulong PrevWordHash,
    ulong NextWordHash,
    int MaxSegments = 3);

/// <summary>
/// Constrained 2D dynamic-programming Viterbi word segmenter recovering 2- and 3-word glued runs (TYP-D01..D04),
/// missing compound hyphens (TYP-D13), bottom-row-as-spacebar bleeds (TYP-K02), and
/// prefix/suffix-anchored glued words with embedded typos (TYP-H05, TYP-H06, TYP-H13, TYP-H14).
/// </summary>
public sealed class ViterbiWordSegmenter<TTag>(
    IMorphologicalLexicon<TTag> lexicon,
    NgramLanguageModel ngramModel,
    VirtualSymSpellEngine<TTag> symSpell,
    IReadOnlySet<char> allowedSingleChars,
    IReadOnlySet<char> bottomRowSpaceConfusables,
    IMorphologicalContextScorer<TTag>? morphScorer = null,
    ThreadSafeFuzzyMatcher<TTag>? fuzzyMatcher = null)
    where TTag : MorphologicalTag
{
    private const int MaxSegmentWordLength = 36;
    private const byte MinTwoCharPartFrequency = 14;
    private const byte MinThreeCharPartFrequency = 12;

    private readonly IMorphologicalLexicon<TTag> _lexicon = lexicon ?? throw new ArgumentNullException(nameof(lexicon));
    private readonly NgramLanguageModel _ngramModel = ngramModel ?? throw new ArgumentNullException(nameof(ngramModel));
    private readonly VirtualSymSpellEngine<TTag> _symSpell = symSpell ?? throw new ArgumentNullException(nameof(symSpell));
    private readonly IReadOnlySet<char> _allowedSingleChars = allowedSingleChars ?? throw new ArgumentNullException(nameof(allowedSingleChars));
    private readonly IReadOnlySet<char> _bottomRowSpaceConfusables = bottomRowSpaceConfusables ?? throw new ArgumentNullException(nameof(bottomRowSpaceConfusables));
    private readonly IMorphologicalContextScorer<TTag>? _morphScorer = morphScorer;
    private readonly ThreadSafeFuzzyMatcher<TTag>? _fuzzyMatcher = fuzzyMatcher;

    public void CollectExactSegmentations(
        ReadOnlySpan<char> word,
        SegmentationContext context,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        int len = word.Length;
        if (len < 4 || len > MaxSegmentWordLength)
            return;

        // 1. TYP-D13: Missing hyphen inside valid compound ("поукраїнськи" -> "по-українськи")
        CollectHyphenInsertions(word, destination);

        // 2. Constrained 2D Viterbi DP dp[seg, pos] with strictly positive step costs
        int maxSeg = Math.Clamp(context.MaxSegments, 2, 4);
        int stride = len + 1;
        Span<DpState> dp = stackalloc DpState[(maxSeg + 1) * stride];
        for (int idx = 0; idx < dp.Length; idx++)
            dp[idx] = DpState.Unreachable;

        dp[0] = new DpState(0f, -1, context.PrevWordHash, byte.MaxValue, InternalBigramCount: 0);

        for (int seg = 1; seg <= maxSeg; seg++)
        {
            int prevRow = (seg - 1) * stride;
            int currRow = seg * stride;

            for (int i = 0; i < len; i++)
            {
                DpState prevState = dp[prevRow + i];
                if (!prevState.IsReachable)
                    continue;

                for (int j = i + 1; j <= len; j++)
                {
                    if (i == 0 && j == len)
                        continue;

                    ReadOnlySpan<char> part = word[i..j];
                    if (part.Length == 1 && !_allowedSingleChars.Contains(part[0]))
                        continue;

                    if (!_lexicon.TryGetFrequencyAndTags(part, out byte freq, out TTag[] tags))
                        continue;

                    if (IsBadLexicalFragment(tags))
                        continue;

                    ulong partHash = MurmurHash3.Hash(part);
                    byte biScore = prevState.LastWordHash != 0UL
                        ? _ngramModel.GetBigramScore(prevState.LastWordHash, partHash)
                        : (byte)0;

                    byte rightBi = j == len && context.NextWordHash != 0UL
                        ? _ngramModel.GetBigramScore(partHash, context.NextWordHash)
                        : (byte)0;

                    if (!PassesPartQualityGate(part.Length, freq, biScore, rightBi))
                        continue;

                    float basePartCost = part.Length switch
                    {
                        1 => 1.30f,
                        2 => 1.00f,
                        3 => 0.90f,
                        _ => 0.80f
                    };

                    float freqBonus = (freq / 31.0f) * 0.35f;
                    float biBonus = (biScore / 255.0f) * 0.45f;
                    float rightBiBonus = (rightBi / 255.0f) * 0.35f;
                    float stepCost = Math.Max(0.15f, basePartCost - freqBonus - biBonus - rightBiBonus);
                    float nextCost = prevState.Cost + stepCost;

                    if (nextCost < dp[currRow + j].Cost)
                    {
                        int nextInternalBiCount = prevState.InternalBigramCount + (seg >= 2 && biScore > 0 ? 1 : 0);
                        dp[currRow + j] = new DpState(
                            nextCost,
                            i,
                            partHash,
                            Math.Min(prevState.MinFrequency, freq),
                            nextInternalBiCount);
                    }
                }
            }
        }

        // Emit best 2-segment split and (when supported) best 3-segment split so the Log-Linear Ranker compares both
        for (int seg = 2; seg <= maxSeg; seg++)
        {
            DpState terminal = dp[(seg * stride) + len];
            if (!terminal.IsReachable)
                continue;

            bool hasInternalSupport = terminal.InternalBigramCount > 0 || (_ngramModel.IsEmpty && terminal.MinFrequency >= 16);
            if (seg >= 3 && !hasInternalSupport)
                continue;

            string phrase = ReconstructPhrase(word, dp, seg, len, stride);
            float editCost = seg == 2
                ? (hasInternalSupport || terminal.MinFrequency >= 16 ? 0.55f : 0.85f)
                : 0.72f + (0.16f * (seg - 3));

            destination.Add(new CorrectionCandidate<TTag>(
                phrase,
                editCost,
                terminal.MinFrequency,
                terminal.Cost,
                tagsets: [],
                heuristicConfidence: 0f,
                source: "SymSpell.Split"));
        }

        // 3. TYP-K02: Bottom-row key struck instead of Spacebar ("добриймдень" -> "добрий день")
        CollectBottomRowAsSpaceSplits(word, destination);
    }

    public void CollectAnchoredTypoSplits(
        ReadOnlySpan<char> word,
        ICollection<CorrectionCandidate<TTag>> destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (word.Length < 7 || word.Length > MaxSegmentWordLength)
            return;

        cancellationToken.ThrowIfCancellationRequested();

        int initialCount = destination.Count;

        // Suffix-anchored ("првитсвіт" -> "привіт світ")
        for (int split = 3; split <= word.Length - 3; split++)
        {
            ReadOnlySpan<char> right = word[split..];
            if (!_lexicon.TryGetFrequencyAndTags(right, out byte rightFreq, out TTag[] rightTags) ||
                rightFreq < 8 ||
                IsBadLexicalFragment(rightTags))
            {
                continue;
            }

            ulong rightHash = MurmurHash3.Hash(right);
            string leftSlice = word[..split].ToString();
            IReadOnlyList<CorrectionCandidate<TTag>> leftFixes = ResolveAnchoredPartFixes(leftSlice, cancellationToken);
            int beforeEmit = destination.Count;
            EmitLeftAnchoredFixes(leftFixes, right.ToString(), rightHash, rightFreq, destination);
            if (destination.Count > beforeEmit)
                break;
        }

        if (destination.Count > initialCount)
            return;

        // Prefix-anchored ("привітсвті" -> "привіт світ")
        for (int split = word.Length - 3; split >= 3; split--)
        {
            ReadOnlySpan<char> left = word[..split];
            if (!_lexicon.TryGetFrequencyAndTags(left, out byte leftFreq, out TTag[] leftTags) ||
                leftFreq < 8 ||
                IsBadLexicalFragment(leftTags))
            {
                continue;
            }

            ulong leftHash = MurmurHash3.Hash(left);
            string rightSlice = word[split..].ToString();
            IReadOnlyList<CorrectionCandidate<TTag>> rightFixes = ResolveAnchoredPartFixes(rightSlice, cancellationToken);
            int beforeEmit = destination.Count;
            EmitRightAnchoredFixes(rightFixes, left.ToString(), leftHash, leftFreq, destination);
            if (destination.Count > beforeEmit)
                break;
        }
    }

    private IReadOnlyList<CorrectionCandidate<TTag>> ResolveAnchoredPartFixes(
        string part,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<CorrectionCandidate<TTag>> symHits = _symSpell.GetCandidates(part, cancellationToken);
        if (symHits.Count > 0)
            return symHits;

        if (_fuzzyMatcher is not null && part.Length <= 16)
            return _fuzzyMatcher.Suggest(part, cancellationToken);

        // Language-agnostic 2-edit fallback (1 adjacent transposition + 1 insertion, e.g., "првит" -> "привіт")
        if (part.Length is >= 4 and <= 8)
            return ProbeTranspositionPlusInsertion(part, cancellationToken);

        return [];
    }

    private List<CorrectionCandidate<TTag>> ProbeTranspositionPlusInsertion(
        string part,
        CancellationToken cancellationToken)
    {
        var results = new List<CorrectionCandidate<TTag>>(2);
        IReadOnlyList<char> alphabet = _symSpell.PenaltyMatrix.Alphabet;
        Span<char> swapped = stackalloc char[part.Length];
        Span<char> inserted = stackalloc char[part.Length + 1];

        for (int swapIdx = 0; swapIdx < part.Length - 1; swapIdx++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (part[swapIdx] == part[swapIdx + 1])
                continue;

            part.AsSpan().CopyTo(swapped);
            (swapped[swapIdx], swapped[swapIdx + 1]) = (swapped[swapIdx + 1], swapped[swapIdx]);

            for (int insIdx = 1; insIdx <= swapped.Length; insIdx++)
            {
                swapped[..insIdx].CopyTo(inserted);
                swapped[insIdx..].CopyTo(inserted[(insIdx + 1)..]);

                for (int a = 0; a < alphabet.Count; a++)
                {
                    inserted[insIdx] = alphabet[a];
                    if (!_lexicon.TryGetFrequencyAndTags(inserted, out byte freq, out TTag[] tags) || freq < 10)
                        continue;

                    results.Add(new CorrectionCandidate<TTag>(
                        inserted.ToString(),
                        editDistance: 0.72f,
                        freq,
                        baseScore: 0.72f - (freq * 0.02f),
                        tags,
                        heuristicConfidence: 0.50f,
                        source: "AnchoredFuzzy"));
                }
            }
        }

        results.Sort();
        return results;
    }

    private bool PassesPartQualityGate(int partLength, byte freq, byte biScore, byte rightBi)
    {
        if (biScore > 0 || rightBi > 0)
            return true;

        if (partLength == 1)
            return freq >= 16;

        if (partLength == 2)
            return freq >= MinTwoCharPartFrequency;

        if (partLength == 3)
            return freq >= MinThreeCharPartFrequency;

        return true;
    }

    private bool IsBadLexicalFragment(TTag[] tags)
    {
        if (_morphScorer is null || tags.Length == 0)
            return false;

        var probe = new CorrectionCandidate<TTag>("x", 0f, 0, 0f, tags);
        return _morphScorer.ScoreLexicalFeatures(probe) >= 0.80f;
    }

    private void CollectHyphenInsertions(ReadOnlySpan<char> word, ICollection<CorrectionCandidate<TTag>> destination)
    {
        Span<char> buffer = stackalloc char[word.Length + 1];
        for (int k = 2; k <= word.Length - 2; k++)
        {
            word[..k].CopyTo(buffer);
            buffer[k] = '-';
            word[k..].CopyTo(buffer[(k + 1)..]);

            if (!_lexicon.TryGetFrequencyAndTags(buffer, out byte freq, out TTag[] tags) || IsBadLexicalFragment(tags))
                continue;

            destination.Add(new CorrectionCandidate<TTag>(
                buffer.ToString(),
                editDistance: 0.25f,
                freq,
                baseScore: 0.25f - (freq * 0.025f) - 0.35f,
                tags,
                heuristicConfidence: 0.88f,
                source: "CompoundHyphenInsert"));
        }
    }

    private void CollectBottomRowAsSpaceSplits(ReadOnlySpan<char> word, ICollection<CorrectionCandidate<TTag>> destination)
    {
        if (word.Length < 6 || _bottomRowSpaceConfusables.Count == 0)
            return;

        for (int k = 2; k <= word.Length - 3; k++)
        {
            if (!_bottomRowSpaceConfusables.Contains(word[k]))
                continue;

            ReadOnlySpan<char> left = word[..k];
            ReadOnlySpan<char> right = word[(k + 1)..];
            if (!_lexicon.TryGetFrequencyAndTags(left, out byte lFreq, out TTag[] lTags) ||
                !_lexicon.TryGetFrequencyAndTags(right, out byte rFreq, out TTag[] rTags) ||
                IsBadLexicalFragment(lTags) ||
                IsBadLexicalFragment(rTags))
            {
                continue;
            }

            byte bi = _ngramModel.IsEmpty
                ? (byte)0
                : _ngramModel.GetBigramScore(MurmurHash3.Hash(left), MurmurHash3.Hash(right));

            bool strongLongPairFallback = left.Length >= 4 && right.Length >= 4 && lFreq >= 6 && rFreq >= 6;
            if (!_ngramModel.IsEmpty && bi == 0 && !strongLongPairFallback)
                continue;

            if (_ngramModel.IsEmpty && (lFreq < 12 || rFreq < 12))
                continue;

            string phrase = string.Concat(left, " ", right);
            byte minFreq = Math.Min(lFreq, rFreq);
            float editDist = bi > 0 ? 0.55f : 0.72f;
            float confidence = bi > 0 ? 0.70f : 0.55f;

            destination.Add(new CorrectionCandidate<TTag>(
                phrase,
                editDistance: editDist,
                minFreq,
                baseScore: editDist - (minFreq * 0.022f) - ((bi / 255f) * 0.50f),
                tagsets: [],
                heuristicConfidence: confidence,
                source: "SymSpell.Split"));
        }
    }

    private void EmitLeftAnchoredFixes(
        IReadOnlyList<CorrectionCandidate<TTag>> fixes,
        string rightAnchor,
        ulong rightHash,
        byte rightFreq,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        int cap = Math.Min(fixes.Count, 3);
        for (int i = 0; i < cap; i++)
        {
            CorrectionCandidate<TTag> fix = fixes[i];
            if (fix.EditDistance > 1.05f || fix.Word.Contains(' '))
                continue;

            byte bi = _ngramModel.IsEmpty
                ? (byte)0
                : _ngramModel.GetBigramScore(MurmurHash3.Hash(fix.Word), rightHash);

            bool strongLongFallback = fix.EditDistance <= 0.65f &&
                                      fix.Word.Length >= 4 &&
                                      rightAnchor.Length >= 4 &&
                                      fix.Frequency >= 8 &&
                                      rightFreq >= 8;

            if (!_ngramModel.IsEmpty && bi == 0 && !strongLongFallback)
                continue;

            if (_ngramModel.IsEmpty && fix.Frequency < 12)
                continue;

            float editCost = (bi > 0 ? 0.45f : 0.62f) + fix.EditDistance;
            byte minFreq = Math.Min(fix.Frequency, rightFreq);
            destination.Add(new CorrectionCandidate<TTag>(
                $"{fix.Word} {rightAnchor}",
                editCost,
                minFreq,
                baseScore: editCost - (minFreq * 0.02f) - ((bi / 255f) * 0.60f),
                tagsets: [],
                heuristicConfidence: bi > 0 ? 0.65f : 0.45f,
                source: "SymSpell.Split"));
        }
    }

    private void EmitRightAnchoredFixes(
        IReadOnlyList<CorrectionCandidate<TTag>> fixes,
        string leftAnchor,
        ulong leftHash,
        byte leftFreq,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        int cap = Math.Min(fixes.Count, 3);
        for (int i = 0; i < cap; i++)
        {
            CorrectionCandidate<TTag> fix = fixes[i];
            if (fix.EditDistance > 1.05f || fix.Word.Contains(' '))
                continue;

            byte bi = _ngramModel.IsEmpty
                ? (byte)0
                : _ngramModel.GetBigramScore(leftHash, MurmurHash3.Hash(fix.Word));

            bool strongLongFallback = fix.EditDistance <= 0.65f &&
                                      leftAnchor.Length >= 4 &&
                                      fix.Word.Length >= 4 &&
                                      leftFreq >= 8 &&
                                      fix.Frequency >= 8;

            if (!_ngramModel.IsEmpty && bi == 0 && !strongLongFallback)
                continue;

            if (_ngramModel.IsEmpty && fix.Frequency < 12)
                continue;

            float editCost = (bi > 0 ? 0.45f : 0.62f) + fix.EditDistance;
            byte minFreq = Math.Min(fix.Frequency, leftFreq);
            destination.Add(new CorrectionCandidate<TTag>(
                $"{leftAnchor} {fix.Word}",
                editCost,
                minFreq,
                baseScore: editCost - (minFreq * 0.02f) - ((bi / 255f) * 0.60f),
                tagsets: [],
                heuristicConfidence: bi > 0 ? 0.65f : 0.45f,
                source: "SymSpell.Split"));
        }
    }

    private static string ReconstructPhrase(
        ReadOnlySpan<char> word,
        ReadOnlySpan<DpState> dp,
        int segments,
        int len,
        int stride)
    {
        var parts = new List<string>(segments);
        int cursor = len;
        int seg = segments;

        while (seg > 0 && cursor > 0)
        {
            int prev = dp[(seg * stride) + cursor].PrevIndex;
            parts.Add(word[prev..cursor].ToString());
            cursor = prev;
            seg--;
        }

        parts.Reverse();
        return string.Join(' ', parts);
    }

    private readonly record struct DpState(
        float Cost,
        int PrevIndex,
        ulong LastWordHash,
        byte MinFrequency,
        int InternalBigramCount)
    {
        public static DpState Unreachable { get; } = new(float.PositiveInfinity, -1, 0UL, 0, 0);
        public bool IsReachable => !float.IsPositiveInfinity(Cost);
    }
}
