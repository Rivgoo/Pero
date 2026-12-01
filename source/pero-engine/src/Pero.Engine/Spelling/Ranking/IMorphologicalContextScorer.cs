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
/// Optional language-specific plugin scoring grammatical agreement and lexical quality features
/// between spelling correction candidates and surrounding disambiguated syntactic context.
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

    /// <summary>
    /// Returns a normalized penalty in [0, 1] for substandard, archaic, rare, or vulgar lexicon entries
    /// so standard modern forms win close ranking ties.
    /// </summary>
    float ScoreLexicalFeatures(CorrectionCandidate<TTag> candidate) => 0f;
}
