using Pero.Core.Common.Guards;
using Pero.Core.Morphology;

namespace Pero.Engine.Spelling.Candidates;

/// <summary>
/// Intermediate spelling candidate produced by heuristics, SymSpell, or fuzzy automaton search prior to contextual ranking.
/// </summary>
public readonly struct CorrectionCandidate<TTag>
    : IEquatable<CorrectionCandidate<TTag>>, IComparable<CorrectionCandidate<TTag>>
    where TTag : MorphologicalTag
{
    public CorrectionCandidate(
        string word,
        float editDistance,
        byte frequency,
        float baseScore,
        IReadOnlyList<TTag>? tagsets = null,
        float heuristicConfidence = 0f,
        string source = "Lexicon")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(word);
        Guard.NonNegative(editDistance);
        Guard.Finite(baseScore);
        Guard.InRange(heuristicConfidence, 0f, 1f);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        Word = word;
        EditDistance = editDistance;
        Frequency = frequency;
        BaseScore = baseScore;
        Tagsets = tagsets ?? [];
        HeuristicConfidence = heuristicConfidence;
        Source = source;
    }

    public string Word { get; }
    public float EditDistance { get; }
    public byte Frequency { get; }
    public float BaseScore { get; }
    public IReadOnlyList<TTag> Tagsets { get; }
    public float HeuristicConfidence { get; }
    public string Source { get; }

    public int CompareTo(CorrectionCandidate<TTag> other)
    {
        int scoreComparison = BaseScore.CompareTo(other.BaseScore);
        if (scoreComparison != 0)
            return scoreComparison;

        int freqComparison = other.Frequency.CompareTo(Frequency);
        if (freqComparison != 0)
            return freqComparison;

        return string.CompareOrdinal(Word, other.Word);
    }

    public bool Equals(CorrectionCandidate<TTag> other) =>
        string.Equals(Word, other.Word, StringComparison.Ordinal) &&
        EditDistance.Equals(other.EditDistance) &&
        Frequency == other.Frequency &&
        BaseScore.Equals(other.BaseScore) &&
        HeuristicConfidence.Equals(other.HeuristicConfidence) &&
        string.Equals(Source, other.Source, StringComparison.Ordinal);

    public override bool Equals(object? obj) =>
        obj is CorrectionCandidate<TTag> other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(Word, EditDistance, Frequency, BaseScore, HeuristicConfidence, Source);

    public static bool operator ==(CorrectionCandidate<TTag> left, CorrectionCandidate<TTag> right) => left.Equals(right);
    public static bool operator !=(CorrectionCandidate<TTag> left, CorrectionCandidate<TTag> right) => !left.Equals(right);
    public static bool operator <(CorrectionCandidate<TTag> left, CorrectionCandidate<TTag> right) => left.CompareTo(right) < 0;
    public static bool operator <=(CorrectionCandidate<TTag> left, CorrectionCandidate<TTag> right) => left.CompareTo(right) <= 0;
    public static bool operator >(CorrectionCandidate<TTag> left, CorrectionCandidate<TTag> right) => left.CompareTo(right) > 0;
    public static bool operator >=(CorrectionCandidate<TTag> left, CorrectionCandidate<TTag> right) => left.CompareTo(right) >= 0;

    public override string ToString() => $"{Word} (Base:{BaseScore:F2} Dist:{EditDistance:F2} Freq:{Frequency} [{Source}])";
}
