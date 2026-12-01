using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;

namespace Pero.Engine.Spelling.Resolvers;

/// <summary>
/// Tier-1D deterministic resolver for intra-word syllable dittography (TYP-B11),
/// mobile predictive-bar suffix stutter (TYP-K16), and bigram haplography (TYP-B10).
/// </summary>
public sealed class SyllableStutterResolver<TTag>(IMorphologicalLexicon<TTag> lexicon)
    where TTag : MorphologicalTag
{
    private const int MaxWordLength = 48;
    private const float SuffixStutterCost = 0.25f;
    private const float DittographyCost = 0.28f;
    private const float HaplographyCost = 0.35f;

    private readonly IMorphologicalLexicon<TTag> _lexicon = lexicon ?? throw new ArgumentNullException(nameof(lexicon));

    public void CollectCandidates(
        ReadOnlySpan<char> word,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (word.Length < 4 || word.Length > MaxWordLength)
            return;

        Span<char> buffer = stackalloc char[word.Length + 2];

        CollectSuffixStutter(word, destination);
        CollectInteriorDittography(word, buffer, destination);
        CollectBigramHaplography(word, buffer, destination);
    }

    private void CollectSuffixStutter(ReadOnlySpan<char> word, ICollection<CorrectionCandidate<TTag>> destination)
    {
        int maxSuffixLen = Math.Min(6, (word.Length - 2) / 2);
        for (int k = 2; k <= maxSuffixLen; k++)
        {
            ReadOnlySpan<char> tail = word[^k..];
            ReadOnlySpan<char> prev = word[^(2 * k)..^k];
            if (!tail.SequenceEqual(prev))
                continue;

            ReadOnlySpan<char> collapsed = word[..^k];
            TryEmit(collapsed, SuffixStutterCost, 0.90f, "SuffixStutter", destination);
        }
    }

    private void CollectInteriorDittography(
        ReadOnlySpan<char> word,
        Span<char> buffer,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        for (int k = 2; k <= 4; k++)
        {
            int limit = word.Length - (2 * k);
            for (int i = 0; i <= limit; i++)
            {
                if (!word.Slice(i, k).SequenceEqual(word.Slice(i + k, k)))
                    continue;

                word[..(i + k)].CopyTo(buffer);
                word[(i + (2 * k))..].CopyTo(buffer[(i + k)..]);
                ReadOnlySpan<char> collapsed = buffer[..(word.Length - k)];
                TryEmit(collapsed, DittographyCost, 0.88f, "SyllableDittography", destination);
            }
        }
    }

    private void CollectBigramHaplography(
        ReadOnlySpan<char> word,
        Span<char> buffer,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        if (word.Length < 5)
            return;

        for (int i = 0; i <= word.Length - 2; i++)
        {
            word[..(i + 2)].CopyTo(buffer);
            word.Slice(i, 2).CopyTo(buffer[(i + 2)..]);
            word[(i + 2)..].CopyTo(buffer[(i + 4)..]);
            ReadOnlySpan<char> expanded = buffer[..(word.Length + 2)];
            TryEmit(expanded, HaplographyCost, 0.82f, "SyllableHaplography", destination);
        }
    }

    private void TryEmit(
        ReadOnlySpan<char> candidateSpan,
        float editCost,
        float confidence,
        string source,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        if (!_lexicon.TryGetFrequencyAndTags(candidateSpan, out byte freq, out TTag[] tags))
            return;

        float baseScore = editCost - (freq * 0.025f) - (confidence * 0.35f);
        destination.Add(new CorrectionCandidate<TTag>(
            candidateSpan.ToString(),
            editCost,
            freq,
            baseScore,
            tags,
            confidence,
            source));
    }
}
