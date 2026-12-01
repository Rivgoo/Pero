using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Data.Anagrams;
using Pero.Engine.Spelling.Candidates;
using Pero.Formats.Anagrams;

namespace Pero.Engine.Spelling.Resolvers;

/// <summary>
/// Tier-1B O(1) anagram and multi-character permutation resolver (TYP-B03..TYP-B07)
/// backed by <see cref="AnagramIndex"/>, scored with duplicate-safe Kendall-Tau adjacent-inversion distance
/// and psycholinguistic exterior-letter invariance.
/// </summary>
public sealed class AnagramCandidateResolver<TTag>(
    AnagramIndex anagramIndex,
    IMorphologicalLexicon<TTag> lexicon)
    where TTag : MorphologicalTag
{
    private const int MinAnagramLength = 5;
    private const int MinNearAnagramLength = 6;
    private const int MaxAnagramLength = 24;
    private const float ExactAnagramConfidence = 0.90f;
    private const float NearAnagramConfidence = 0.72f;
    private const float NearAnagramBasePenalty = 0.45f;

    private readonly AnagramIndex _anagramIndex = anagramIndex ?? throw new ArgumentNullException(nameof(anagramIndex));
    private readonly IMorphologicalLexicon<TTag> _lexicon = lexicon ?? throw new ArgumentNullException(nameof(lexicon));

    public void CollectCandidates(
        ReadOnlySpan<char> word,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (_anagramIndex.IsEmpty || word.Length < MinAnagramLength || word.Length > MaxAnagramLength)
            return;

        Span<char> sorted = stackalloc char[word.Length];
        word.CopyTo(sorted);
        AnagramSignatureHasher.SortCharacters(sorted);

        var matchedForms = new List<string>(4);
        _anagramIndex.LookupBySortedSignature(sorted, matchedForms);

        if (matchedForms.Count > 0)
        {
            ScoreAndEmit(word, matchedForms, basePenalty: 0f, destination);
            return;
        }

        if (word.Length >= MinNearAnagramLength)
            CollectOneDeletionNearAnagrams(word, sorted, matchedForms, destination);
    }

    /// <summary>
    /// Computes the exact minimum number of adjacent character transpositions required to transform
    /// <paramref name="typed"/> into <paramref name="candidate"/> (duplicate-safe Kendall-Tau distance).
    /// </summary>
    public static int ComputeKendallTauInversions(ReadOnlySpan<char> typed, ReadOnlySpan<char> candidate)
    {
        if (typed.Length != candidate.Length)
            return Math.Max(typed.Length, candidate.Length);

        int len = typed.Length;
        if (len <= 1)
            return 0;

        Span<int> targetPositions = len <= 64 ? stackalloc int[len] : new int[len];
        Span<bool> consumed = len <= 64 ? stackalloc bool[len] : new bool[len];

        for (int i = 0; i < len; i++)
        {
            char c = typed[i];
            int match = -1;
            for (int j = 0; j < len; j++)
            {
                if (!consumed[j] && candidate[j] == c)
                {
                    consumed[j] = true;
                    match = j;
                    break;
                }
            }

            if (match < 0)
                return len;

            targetPositions[i] = match;
        }

        int inversions = 0;
        for (int i = 0; i < len; i++)
        {
            for (int j = i + 1; j < len; j++)
            {
                if (targetPositions[i] > targetPositions[j])
                    inversions++;
            }
        }

        return inversions;
    }

    private void CollectOneDeletionNearAnagrams(
        ReadOnlySpan<char> originalWord,
        ReadOnlySpan<char> sorted,
        List<string> scratchForms,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        Span<char> reduced = stackalloc char[sorted.Length - 1];
        char lastRemoved = '\0';

        for (int i = 0; i < sorted.Length; i++)
        {
            if (sorted[i] == lastRemoved)
                continue;

            lastRemoved = sorted[i];
            sorted[..i].CopyTo(reduced);
            sorted[(i + 1)..].CopyTo(reduced[i..]);

            scratchForms.Clear();
            _anagramIndex.LookupBySortedSignature(reduced, scratchForms);

            if (scratchForms.Count > 0)
                ScoreAndEmit(originalWord, scratchForms, NearAnagramBasePenalty, destination);
        }
    }

    private void ScoreAndEmit(
        ReadOnlySpan<char> typed,
        List<string> forms,
        float basePenalty,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        for (int i = 0; i < forms.Count; i++)
        {
            string candidate = forms[i];
            if (!_lexicon.TryGetFrequencyAndTags(candidate.AsSpan(), out byte freq, out TTag[] tags))
                continue;

            int inversions = candidate.Length == typed.Length
                ? ComputeKendallTauInversions(typed, candidate.AsSpan())
                : 2;

            float boundaryPenalty =
                (typed[0] != candidate[0] ? 0.30f : 0f) +
                (typed[^1] != candidate[^1] ? 0.22f : 0f);

            float editCost = Math.Min(1.75f, basePenalty + (0.14f * inversions) + boundaryPenalty);
            float confidence = basePenalty == 0f ? ExactAnagramConfidence : NearAnagramConfidence;
            float baseScore = editCost - (freq * 0.025f) - (confidence * 0.35f);

            destination.Add(new CorrectionCandidate<TTag>(
                candidate,
                editCost,
                freq,
                baseScore,
                tags,
                confidence,
                "AnagramIndex"));
        }
    }
}
