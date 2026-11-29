using Pero.Core.Morphology;

namespace Pero.Engine.Spelling.Candidates;

public readonly struct ScoredCandidate<TTag>
    : IEquatable<ScoredCandidate<TTag>>, IComparable<ScoredCandidate<TTag>>
    where TTag : MorphologicalTag
{
    public ScoredCandidate(CorrectionCandidate<TTag> candidate, ScoreBreakdown breakdown)
    {
        Candidate = candidate;
        Breakdown = breakdown;
    }

    public CorrectionCandidate<TTag> Candidate { get; }
    public ScoreBreakdown Breakdown { get; }

    public int CompareTo(ScoredCandidate<TTag> other)
    {
        int energyCmp = Breakdown.TotalEnergy.CompareTo(other.Breakdown.TotalEnergy);
        if (energyCmp != 0)
            return energyCmp;

        return Candidate.CompareTo(other.Candidate);
    }

    public bool Equals(ScoredCandidate<TTag> other) =>
        Candidate.Equals(other.Candidate) && Breakdown.Equals(other.Breakdown);

    public override bool Equals(object? obj) =>
        obj is ScoredCandidate<TTag> other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Candidate, Breakdown);

    public static bool operator ==(ScoredCandidate<TTag> left, ScoredCandidate<TTag> right) => left.Equals(right);
    public static bool operator !=(ScoredCandidate<TTag> left, ScoredCandidate<TTag> right) => !left.Equals(right);
    public static bool operator <(ScoredCandidate<TTag> left, ScoredCandidate<TTag> right) => left.CompareTo(right) < 0;
    public static bool operator <=(ScoredCandidate<TTag> left, ScoredCandidate<TTag> right) => left.CompareTo(right) <= 0;
    public static bool operator >(ScoredCandidate<TTag> left, ScoredCandidate<TTag> right) => left.CompareTo(right) > 0;
    public static bool operator >=(ScoredCandidate<TTag> left, ScoredCandidate<TTag> right) => left.CompareTo(right) >= 0;
}
