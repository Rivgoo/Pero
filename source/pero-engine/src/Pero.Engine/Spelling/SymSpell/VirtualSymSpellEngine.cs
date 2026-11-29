using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Penalty;

namespace Pero.Engine.Spelling.SymSpell;

/// <summary>
/// Generates 1-edit candidates (deletion, transposition, substitution, insertion) and word-split candidates
/// directly against any <see cref="IMorphologicalLexicon{TTag}"/> using bounded weighted penalties.
/// </summary>
public sealed class VirtualSymSpellEngine<TTag> where TTag : MorphologicalTag
{
    private readonly IMorphologicalLexicon<TTag> _lexicon;
    private readonly SafePenaltyMatrix _penaltyMatrix;
    private readonly SymSpellOptions _options;

    public VirtualSymSpellEngine(
        IMorphologicalLexicon<TTag> lexicon,
        SafePenaltyMatrix penaltyMatrix,
        SymSpellOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(penaltyMatrix);

        _lexicon = lexicon;
        _penaltyMatrix = penaltyMatrix;
        _options = options ?? new SymSpellOptions();
    }

    public IReadOnlyList<CorrectionCandidate<TTag>> GetCandidates(string word, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length > _options.MaxWordLength)
            return [];

        cancellationToken.ThrowIfCancellationRequested();

        var bestByWord = new Dictionary<string, CorrectionCandidate<TTag>>(StringComparer.Ordinal);
        Span<char> buffer = stackalloc char[word.Length + 1];

        CollectDeletions(word, buffer, bestByWord);
        cancellationToken.ThrowIfCancellationRequested();

        CollectTranspositions(word, buffer, bestByWord);
        cancellationToken.ThrowIfCancellationRequested();

        CollectSubstitutions(word, buffer, bestByWord);
        cancellationToken.ThrowIfCancellationRequested();

        CollectInsertions(word, buffer, bestByWord);

        if (bestByWord.Count == 0)
            return [];

        var results = new List<CorrectionCandidate<TTag>>(bestByWord.Values);
        results.Sort();
        return results;
    }

    public IReadOnlyList<CorrectionCandidate<TTag>> GetSplitCandidates(string word, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length < _options.MinSplitWordLength)
            return [];

        cancellationToken.ThrowIfCancellationRequested();

        int minPart = _options.MinSplitPartLength;
        if (word.Length < minPart * 2)
            return [];

        var candidates = new List<CorrectionCandidate<TTag>>();
        ReadOnlySpan<char> fullSpan = word.AsSpan();

        for (int split = minPart; split <= fullSpan.Length - minPart; split++)
        {
            ReadOnlySpan<char> left = fullSpan[..split];
            ReadOnlySpan<char> right = fullSpan[split..];

            if (!_lexicon.TryGetFrequencyAndTags(left, out byte leftFreq, out _) ||
                !_lexicon.TryGetFrequencyAndTags(right, out byte rightFreq, out _))
            {
                continue;
            }

            float editCost = left.Length == 1 || right.Length == 1
                ? _options.SingleCharSplitCost
                : _options.MultiCharSplitCost;

            byte minFreq = Math.Min(leftFreq, rightFreq);
            float baseScore = editCost - (minFreq * _options.FrequencyWeight);
            string combined = string.Concat(left, " ", right);

            candidates.Add(new CorrectionCandidate<TTag>(
                combined,
                editCost,
                minFreq,
                baseScore,
                tagsets: [],
                heuristicConfidence: 0f,
                source: "SymSpell.Split"));
        }

        candidates.Sort();
        return candidates;
    }

    private void CollectDeletions(
        string word,
        Span<char> buffer,
        Dictionary<string, CorrectionCandidate<TTag>> bestByWord)
    {
        if (word.Length <= 1)
            return;

        ReadOnlySpan<char> wordSpan = word.AsSpan();

        for (int i = 0; i < word.Length; i++)
        {
            wordSpan[..i].CopyTo(buffer);
            wordSpan[(i + 1)..].CopyTo(buffer[i..]);

            float multiplier = _penaltyMatrix.GetPositionalMultiplier(i, word.Length);
            bool isRepeated = (i > 0 && word[i] == word[i - 1]) || (i < word.Length - 1 && word[i] == word[i + 1]);
            float stepCost = isRepeated
                ? _options.RepeatedCharDeletionCost
                : _penaltyMatrix.GetDeletionCost(word[i]);

            float totalCost = stepCost * multiplier;
            TryRecordCandidate(buffer[..(word.Length - 1)], totalCost, bestByWord);
        }
    }

    private void CollectTranspositions(
        string word,
        Span<char> buffer,
        Dictionary<string, CorrectionCandidate<TTag>> bestByWord)
    {
        if (word.Length < 2)
            return;

        word.AsSpan().CopyTo(buffer);
        Span<char> window = buffer[..word.Length];

        for (int i = 0; i < word.Length - 1; i++)
        {
            if (window[i] == window[i + 1])
                continue;

            (window[i], window[i + 1]) = (window[i + 1], window[i]);

            float totalCost = _options.TranspositionCost * _penaltyMatrix.GetPositionalMultiplier(i, word.Length);
            TryRecordCandidate(window, totalCost, bestByWord);

            (window[i], window[i + 1]) = (window[i + 1], window[i]);
        }
    }

    private void CollectSubstitutions(
        string word,
        Span<char> buffer,
        Dictionary<string, CorrectionCandidate<TTag>> bestByWord)
    {
        word.AsSpan().CopyTo(buffer);
        Span<char> window = buffer[..word.Length];
        IReadOnlyList<char> alphabet = _penaltyMatrix.Alphabet;

        for (int i = 0; i < word.Length; i++)
        {
            char originalChar = word[i];
            float multiplier = _penaltyMatrix.GetPositionalMultiplier(i, word.Length);

            for (int a = 0; a < alphabet.Count; a++)
            {
                char candidateChar = alphabet[a];
                if (candidateChar == originalChar)
                    continue;

                float totalCost = _penaltyMatrix.GetSubstitutionCost(originalChar, candidateChar) * multiplier;
                if (totalCost <= _options.MaxSubstitutionStepCost)
                {
                    window[i] = candidateChar;
                    TryRecordCandidate(window, totalCost, bestByWord);
                }
            }

            window[i] = originalChar;
        }
    }

    private void CollectInsertions(
        string word,
        Span<char> buffer,
        Dictionary<string, CorrectionCandidate<TTag>> bestByWord)
    {
        ReadOnlySpan<char> wordSpan = word.AsSpan();
        Span<char> window = buffer[..(word.Length + 1)];
        IReadOnlyList<char> alphabet = _penaltyMatrix.Alphabet;

        for (int i = 0; i <= word.Length; i++)
        {
            wordSpan[..i].CopyTo(window);
            wordSpan[i..].CopyTo(window[(i + 1)..]);

            float multiplier = _penaltyMatrix.GetPositionalMultiplier(i, word.Length + 1);

            for (int a = 0; a < alphabet.Count; a++)
            {
                char insertedChar = alphabet[a];
                window[i] = insertedChar;

                float totalCost = _penaltyMatrix.GetInsertionCost(insertedChar) * multiplier;
                TryRecordCandidate(window, totalCost, bestByWord);
            }
        }
    }

    private void TryRecordCandidate(
        ReadOnlySpan<char> candidateSpan,
        float editCost,
        Dictionary<string, CorrectionCandidate<TTag>> bestByWord)
    {
        if (!_lexicon.TryGetFrequencyAndTags(candidateSpan, out byte frequency, out TTag[] tags))
            return;

        float baseScore = editCost - (frequency * _options.FrequencyWeight);
        string word = candidateSpan.ToString();
        var candidate = new CorrectionCandidate<TTag>(
            word,
            editCost,
            frequency,
            baseScore,
            tags,
            heuristicConfidence: 0f,
            source: "SymSpell");

        if (!bestByWord.TryGetValue(word, out CorrectionCandidate<TTag> existing) || candidate.BaseScore < existing.BaseScore)
            bestByWord[word] = candidate;
    }
}
