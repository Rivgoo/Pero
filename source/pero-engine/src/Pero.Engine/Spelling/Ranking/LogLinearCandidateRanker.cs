using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Structure;
using Pero.Formats.Hashing;

namespace Pero.Engine.Spelling.Ranking;

/// <summary>
/// Ranks spelling candidates using a unified, normalized Log-Linear energy objective combining edit distance,
/// unigram frequency, bidirectional bigram/trigram context, morphological agreement, document vocabulary,
/// and linguistic heuristic confidence.
/// </summary>
public sealed class LogLinearCandidateRanker<TTag> where TTag : MorphologicalTag
{
    private readonly NgramLanguageModel _ngramModel;
    private readonly SpellingScoringWeights _weights;
    private readonly IMorphologicalContextScorer<TTag>? _morphScorer;
    private readonly IMorphologicalLexicon<TTag>? _lexicon;

    public LogLinearCandidateRanker(
        NgramLanguageModel ngramModel,
        SpellingScoringWeights? weights = null,
        IMorphologicalContextScorer<TTag>? morphologicalScorer = null,
        IMorphologicalLexicon<TTag>? lexicon = null)
    {
        ArgumentNullException.ThrowIfNull(ngramModel);

        _ngramModel = ngramModel;
        _weights = weights ?? SpellingScoringWeights.Default;
        _morphScorer = morphologicalScorer;
        _lexicon = lexicon;
    }

    public IReadOnlyList<ScoredCandidate<TTag>> Rank(
        AnalyzedDocument document,
        Token errorToken,
        IReadOnlyList<CorrectionCandidate<TTag>> candidates,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(errorToken);
        ArgumentNullException.ThrowIfNull(candidates);

        cancellationToken.ThrowIfCancellationRequested();

        if (candidates.Count == 0)
            return [];

        Sentence? sentence = ResolveSentence(document, errorToken);
        (Token? prevToken, Token? nextToken) = ResolveNeighborTokens(document, sentence, errorToken);

        ulong prevHash = prevToken is { Kind: TokenKind.Word } ? MurmurHash3.Hash(prevToken.NormalizedText) : 0UL;
        ulong nextHash = nextToken is { Kind: TokenKind.Word } ? MurmurHash3.Hash(nextToken.NormalizedText) : 0UL;

        document.Annotations.TryGetLayer<ISessionVocabularyLayer>(out ISessionVocabularyLayer? sessionVocab);
        document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphLayer);

        IReadOnlyList<CorrectionCandidate<TTag>> workingPool = candidates;
        IMorphologicalAgreementContext? agreementContext = null;

        if (_morphScorer is not null)
        {
            agreementContext = _morphScorer.BuildContext(sentence, errorToken, morphLayer);
            if (agreementContext is { IsUnconstrained: false } && _lexicon is not null)
                workingPool = _morphScorer.ExpandCandidates(candidates, agreementContext, _lexicon);
        }

        var deduplicated = new Dictionary<string, ScoredCandidate<TTag>>(workingPool.Count, StringComparer.Ordinal);

        for (int i = 0; i < workingPool.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            CorrectionCandidate<TTag> candidate = workingPool[i];
            ScoreBreakdown breakdown = ComputeBreakdown(candidate, prevHash, nextHash, sessionVocab, agreementContext);
            var scored = new ScoredCandidate<TTag>(candidate, breakdown);

            if (!deduplicated.TryGetValue(candidate.Word, out ScoredCandidate<TTag> existing) ||
                scored.Breakdown.TotalEnergy < existing.Breakdown.TotalEnergy)
            {
                deduplicated[candidate.Word] = scored;
            }
        }

        var ranked = new List<ScoredCandidate<TTag>>(deduplicated.Values);
        ranked.Sort();
        return ranked;
    }

    private ScoreBreakdown ComputeBreakdown(
        CorrectionCandidate<TTag> candidate,
        ulong prevHash,
        ulong nextHash,
        ISessionVocabularyLayer? sessionVocab,
        IMorphologicalAgreementContext? agreementContext)
    {
        float editCost = candidate.EditDistance;
        float unigramPrior = Math.Clamp(candidate.Frequency / _weights.MaxUnigramBucket, 0f, 1f);

        (float bigramContext, float trigramContext) = EvaluateNgramContext(candidate.Word, prevHash, nextHash);

        float morphAgreement = _morphScorer is not null && agreementContext is { IsUnconstrained: false }
            ? Math.Clamp(_morphScorer.ScoreAgreement(candidate, agreementContext), -1f, 1f)
            : 0f;

        float sessionBonus = sessionVocab is not null && sessionVocab.ContainsValidWord(candidate.Word)
            ? 1.0f
            : 0f;

        float heuristicConfidence = Math.Clamp(candidate.HeuristicConfidence, 0f, 1f);

        float totalEnergy =
            (_weights.AlphaEdit * editCost) -
            (_weights.AlphaUnigram * unigramPrior) -
            (_weights.AlphaBigram * bigramContext) -
            (_weights.AlphaTrigram * trigramContext) -
            (_weights.AlphaMorphology * morphAgreement) -
            (_weights.AlphaSession * sessionBonus) -
            (_weights.AlphaHeuristic * heuristicConfidence);

        return new ScoreBreakdown(
            totalEnergy,
            editCost,
            unigramPrior,
            bigramContext,
            trigramContext,
            morphAgreement,
            sessionBonus,
            heuristicConfidence);
    }

    private (float BigramContext, float TrigramContext) EvaluateNgramContext(
        string candidateWord,
        ulong prevHash,
        ulong nextHash)
    {
        if (_ngramModel.IsEmpty)
            return (0f, 0f);

        int spaceIndex = candidateWord.IndexOf(' ');
        if (spaceIndex > 0 && spaceIndex < candidateWord.Length - 1)
            return EvaluateSplitNgramContext(candidateWord.AsSpan(), spaceIndex, prevHash, nextHash);

        ulong candHash = MurmurHash3.Hash(candidateWord);
        float bigramSum = 0f;
        int bigramSides = 0;

        if (prevHash != 0UL)
        {
            bigramSum += _ngramModel.GetBigramScore(prevHash, candHash);
            bigramSides++;
        }

        if (nextHash != 0UL)
        {
            bigramSum += _ngramModel.GetBigramScore(candHash, nextHash);
            bigramSides++;
        }

        float bigramNormalized = bigramSides > 0
            ? (bigramSum / bigramSides) / _weights.MaxNgramByteScore
            : 0f;

        float trigramNormalized = prevHash != 0UL && nextHash != 0UL
            ? _ngramModel.GetTrigramScore(prevHash, candHash, nextHash) / _weights.MaxNgramByteScore
            : 0f;

        return (bigramNormalized, trigramNormalized);
    }

    private (float BigramContext, float TrigramContext) EvaluateSplitNgramContext(
        ReadOnlySpan<char> splitPhrase,
        int spaceIndex,
        ulong prevHash,
        ulong nextHash)
    {
        ulong leftHash = MurmurHash3.Hash(splitPhrase[..spaceIndex]);
        ulong rightHash = MurmurHash3.Hash(splitPhrase[(spaceIndex + 1)..]);

        float bigramSum = _ngramModel.GetBigramScore(leftHash, rightHash);
        int bigramCount = 1;

        if (prevHash != 0UL)
        {
            bigramSum += _ngramModel.GetBigramScore(prevHash, leftHash);
            bigramCount++;
        }

        if (nextHash != 0UL)
        {
            bigramSum += _ngramModel.GetBigramScore(rightHash, nextHash);
            bigramCount++;
        }

        float trigramSum = 0f;
        int trigramCount = 0;

        if (prevHash != 0UL)
        {
            trigramSum += _ngramModel.GetTrigramScore(prevHash, leftHash, rightHash);
            trigramCount++;
        }

        if (nextHash != 0UL)
        {
            trigramSum += _ngramModel.GetTrigramScore(leftHash, rightHash, nextHash);
            trigramCount++;
        }

        float bigramNormalized = (bigramSum / bigramCount) / _weights.MaxNgramByteScore;
        float trigramNormalized = trigramCount > 0
            ? (trigramSum / trigramCount) / _weights.MaxNgramByteScore
            : 0f;

        return (bigramNormalized, trigramNormalized);
    }

    private static Sentence? ResolveSentence(AnalyzedDocument document, Token errorToken)
    {
        int idx = errorToken.SentenceIndex;
        return (uint)idx < (uint)document.Sentences.Count ? document.Sentences[idx] : null;
    }

    private static (Token? Prev, Token? Next) ResolveNeighborTokens(
        AnalyzedDocument document,
        Sentence? sentence,
        Token errorToken)
    {
        if (sentence is not null)
            return (sentence.GetPreviousSignificantToken(errorToken), sentence.GetNextSignificantToken(errorToken));

        return (document.GetPreviousSignificantToken(errorToken), document.GetNextSignificantToken(errorToken));
    }
}
