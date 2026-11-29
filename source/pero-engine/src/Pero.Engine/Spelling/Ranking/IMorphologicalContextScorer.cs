using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;

namespace Pero.Engine.Spelling.Ranking;

public interface IMorphologicalAgreementContext
{
    bool IsUnconstrained { get; }
}

/// <summary>
/// Optional language-specific plugin scoring grammatical agreement between spelling correction candidates
/// and surrounding disambiguated syntactic context.
/// </summary>
public interface IMorphologicalContextScorer<TTag> where TTag : MorphologicalTag
{
    IMorphologicalAgreementContext? BuildContext(
        Sentence? sentence,
        Token targetToken,
        IMorphologyLayer? morphologyLayer);

    IReadOnlyList<CorrectionCandidate<TTag>> ExpandCandidates(
        IReadOnlyList<CorrectionCandidate<TTag>> initialCandidates,
        IMorphologicalAgreementContext context,
        IMorphologicalLexicon<TTag> lexicon) =>
        initialCandidates;

    float ScoreAgreement(
        CorrectionCandidate<TTag> candidate,
        IMorphologicalAgreementContext context);
}
