using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Penalty;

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

    /// <summary>
    /// Document-aware context builder permitting scorers to consume richer annotation layers
    /// (such as shallow syntactic constituent layers) while defaulting to <see cref="IMorphologyLayer"/>.
    /// </summary>
    IMorphologicalAgreementContext? BuildContext(
        AnalyzedDocument document,
        Sentence? sentence,
        Token targetToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphologyLayer);
        return BuildContext(sentence, targetToken, morphologyLayer);
    }

    IReadOnlyList<CorrectionCandidate<TTag>> ExpandCandidates(
        IReadOnlyList<CorrectionCandidate<TTag>> initialCandidates,
        IMorphologicalAgreementContext context,
        IMorphologicalLexicon<TTag> lexicon) =>
        initialCandidates;

    /// <summary>
    /// Target-aware paradigm expansion enabling exact kinematics-weighted Damerau-Levenshtein
    /// edit cost calibration against the user's typed token.
    /// </summary>
    IReadOnlyList<CorrectionCandidate<TTag>> ExpandCandidates(
        ReadOnlySpan<char> typedNormalizedWord,
        IReadOnlyList<CorrectionCandidate<TTag>> initialCandidates,
        IMorphologicalAgreementContext context,
        IMorphologicalLexicon<TTag> lexicon,
        SafePenaltyMatrix? penaltyMatrix = null) =>
        ExpandCandidates(initialCandidates, context, lexicon);

    float ScoreAgreement(
        CorrectionCandidate<TTag> candidate,
        IMorphologicalAgreementContext context);

    /// <summary>
    /// Returns a normalized penalty in [0, 1] for substandard, archaic, rare, or vulgar lexicon entries
    /// so standard modern forms win close ranking ties.
    /// </summary>
    float ScoreLexicalFeatures(CorrectionCandidate<TTag> candidate) => 0f;

    /// <summary>
    /// Returns <see langword="true"/> when two candidates occupy compatible grammatical slots
    /// (e.g., identical POS, case, number, and gender), distinguishing stem-diacritic/gemination variants
    /// from intentional inflectional forms.
    /// </summary>
    bool AreMorphologicallyEquivalent(
        CorrectionCandidate<TTag> original,
        CorrectionCandidate<TTag> replacement) => false;
}
