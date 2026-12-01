using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Penalty;

namespace Pero.Engine.Spelling.SymSpell;

/// <summary>
/// Generates kinematics-weighted 1-edit candidates (deletion, transposition, substitution, insertion),
/// double fat-finger pruned candidates (TYP-H12), and word-split candidates directly against any
/// <see cref="IMorphologicalLexicon{TTag}"/> using <see cref="SafePenaltyMatrix"/>.
/// </summary>
public sealed class VirtualSymSpellEngine<TTag> where TTag : MorphologicalTag
{
    private const int MinFatFingerPairWordLength = 7;
    private const int MaxFatFingerPositions = 12;
    private const float FatFingerPairCost = 0.55f;
    private const float FatFingerPairConfidence = 0.80f;
    private const float RepeatedCharInsertionCost = 0.22f;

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

    public SafePenaltyMatrix PenaltyMatrix => _penaltyMatrix;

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

    /// <summary>
    /// Strips pairs of neighbor-adjacent extraneous insertions (TYP-H12: "смистемватизувати" -> "систематизувати")
    /// in O(k^2) FST lookups where k is bounded by <see cref="MaxFatFingerPositions"/>.
    /// </summary>
    public IReadOnlyList<CorrectionCandidate<TTag>> GetFatFingerPrunedCandidates(
        string word,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(word) ||
            word.Length < MinFatFingerPairWordLength ||
            word.Length > _options.MaxWordLength ||
            _penaltyMatrix.Kinematics.AlphabetSize == 0)
        {
            return [];
        }

        cancellationToken.ThrowIfCancellationRequested();

        ReadOnlySpan<char> span = word.AsSpan();
        Span<int> suspectPositions = stackalloc int[MaxFatFingerPositions];
        int suspectCount = 0;

        for (int i = 0; i < span.Length && suspectCount < MaxFatFingerPositions; i++)
        {
            bool adjLeft = i > 0 && (_penaltyMatrix.IsPhysicalNeighbor(span[i], span[i - 1]) || span[i] == span[i - 1]);
            bool adjRight = i + 1 < span.Length && (_penaltyMatrix.IsPhysicalNeighbor(span[i], span[i + 1]) || span[i] == span[i + 1]);
            if (adjLeft || adjRight)
                suspectPositions[suspectCount++] = i;
        }

        if (suspectCount < 2)
            return [];

        var bestByWord = new Dictionary<string, CorrectionCandidate<TTag>>(StringComparer.Ordinal);
        Span<char> buffer = stackalloc char[span.Length - 2];

        for (int a = 0; a < suspectCount - 1; a++)
        {
            int posA = suspectPositions[a];
            for (int b = a + 1; b < suspectCount; b++)
            {
                int posB = suspectPositions[b];
                if (posB == posA + 1)
                    continue;

                span[..posA].CopyTo(buffer);
                span[(posA + 1)..posB].CopyTo(buffer[posA..]);
                span[(posB + 1)..].CopyTo(buffer[(posB - 1)..]);

                if (!_lexicon.TryGetFrequencyAndTags(buffer, out byte freq, out TTag[] tags))
                    continue;

                string candidateWord = buffer.ToString();
                float baseScore = FatFingerPairCost - (freq * _options.FrequencyWeight) - (FatFingerPairConfidence * 0.30f);
                var candidate = new CorrectionCandidate<TTag>(
                    candidateWord,
                    FatFingerPairCost,
                    freq,
                    baseScore,
                    tags,
                    FatFingerPairConfidence,
                    "SymSpell.FatFingerPrune");

                if (!bestByWord.TryGetValue(candidateWord, out CorrectionCandidate<TTag> existing) ||
                    candidate.BaseScore < existing.BaseScore)
                {
                    bestByWord[candidateWord] = candidate;
                }
            }
        }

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
            float stepCost = ResolveDeletionStepCost(wordSpan, i);

            float totalCost = stepCost * multiplier;
            TryRecordCandidate(buffer[..(word.Length - 1)], totalCost, bestByWord);
        }
    }

    private float ResolveDeletionStepCost(ReadOnlySpan<char> word, int index)
    {
        char current = word[index];
        bool isRepeated = (index > 0 && current == word[index - 1]) ||
                          (index + 1 < word.Length && current == word[index + 1]);
        if (isRepeated)
            return _options.RepeatedCharDeletionCost;

        if (index > 0 && index + 1 < word.Length &&
            _penaltyMatrix.IsCollinearGlideArtifact(word[index - 1], current, word[index + 1]))
        {
            return _options.CollinearGlideDeletionCost;
        }

        bool isFatFinger = (index > 0 && _penaltyMatrix.IsPhysicalNeighbor(current, word[index - 1])) ||
                           (index + 1 < word.Length && _penaltyMatrix.IsPhysicalNeighbor(current, word[index + 1]));
        if (isFatFinger)
            return _options.FatFingerDeletionCost;

        if (word.Length >= 4)
        {
            if (index == 0 && _options.LeftEdgeNoiseChars is not null && _options.LeftEdgeNoiseChars.Contains(current))
                return _options.EdgeNoiseDeletionCost;

            if (index == word.Length - 1 && _options.RightEdgeNoiseChars is not null && _options.RightEdgeNoiseChars.Contains(current))
                return _options.EdgeNoiseDeletionCost;
        }

        return _penaltyMatrix.GetDeletionCost(current);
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

            float baseTranspCost = _penaltyMatrix.IsCrossHand(window[i], window[i + 1])
                ? _options.CrossHandTranspositionCost
                : _options.TranspositionCost;

            (window[i], window[i + 1]) = (window[i + 1], window[i]);

            float totalCost = baseTranspCost * _penaltyMatrix.GetPositionalMultiplier(i, word.Length);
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

                bool duplicatesAdjacent = (i > 0 && insertedChar == wordSpan[i - 1]) ||
                                          (i < wordSpan.Length && insertedChar == wordSpan[i]);

                float baseInsCost = duplicatesAdjacent
                    ? Math.Min(RepeatedCharInsertionCost, _penaltyMatrix.GetInsertionCost(insertedChar))
                    : _penaltyMatrix.GetInsertionCost(insertedChar);

                float totalCost = baseInsCost * multiplier;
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
