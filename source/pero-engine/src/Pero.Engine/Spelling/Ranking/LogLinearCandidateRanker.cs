using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Kinematics;
using Pero.Engine.Spelling.Penalty;
using Pero.Engine.Structure;
using Pero.Formats.Hashing;

namespace Pero.Engine.Spelling.Ranking;

/// <summary>
/// Ranks spelling candidates using a unified, normalized 9-feature Log-Linear energy objective combining
/// edit distance, 2D keyboard trajectory MSD, lexical quality features, unigram frequency, bidirectional
/// bigram/trigram context, morphological agreement, document vocabulary, and heuristic confidence.
/// </summary>
public sealed class LogLinearCandidateRanker<TTag> where TTag : MorphologicalTag
{
    private readonly NgramLanguageModel _ngramModel;
    private readonly SpellingScoringWeights _weights;
    private readonly IMorphologicalContextScorer<TTag>? _morphScorer;
    private readonly IMorphologicalLexicon<TTag>? _lexicon;
    private readonly SafePenaltyMatrix? _penaltyMatrix;

    public LogLinearCandidateRanker(
        NgramLanguageModel ngramModel,
        SpellingScoringWeights? weights = null,
        IMorphologicalContextScorer<TTag>? morphologicalScorer = null,
        IMorphologicalLexicon<TTag>? lexicon = null,
        SafePenaltyMatrix? penaltyMatrix = null)
    {
        ArgumentNullException.ThrowIfNull(ngramModel);

        _ngramModel = ngramModel;
        _weights = weights ?? SpellingScoringWeights.Default;
        _morphScorer = morphologicalScorer;
        _lexicon = lexicon;
        _penaltyMatrix = penaltyMatrix;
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

        ReadOnlySpan<char> typedNormalized = errorToken.NormalizedText.AsSpan();
        var scoringContext = new CandidateScoringContext(prevHash, nextHash, sessionVocab, agreementContext);
        var deduplicated = new Dictionary<string, ScoredCandidate<TTag>>(workingPool.Count, StringComparer.Ordinal);

        for (int i = 0; i < workingPool.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            CorrectionCandidate<TTag> candidate = workingPool[i];
            ScoreBreakdown breakdown = ComputeBreakdown(typedNormalized, candidate, in scoringContext);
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

    public ScoredCandidate<TTag> ScoreSingleCandidate(
        AnalyzedDocument document,
        Token targetToken,
        CorrectionCandidate<TTag> candidate)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(targetToken);

        Sentence? sentence = ResolveSentence(document, targetToken);
        (Token? prevToken, Token? nextToken) = ResolveNeighborTokens(document, sentence, targetToken);

        ulong prevHash = prevToken is { Kind: TokenKind.Word } ? MurmurHash3.Hash(prevToken.NormalizedText) : 0UL;
        ulong nextHash = nextToken is { Kind: TokenKind.Word } ? MurmurHash3.Hash(nextToken.NormalizedText) : 0UL;

        document.Annotations.TryGetLayer<ISessionVocabularyLayer>(out ISessionVocabularyLayer? sessionVocab);
        document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphLayer);

        IMorphologicalAgreementContext? agreementContext = _morphScorer?.BuildContext(sentence, targetToken, morphLayer);
        var scoringContext = new CandidateScoringContext(prevHash, nextHash, sessionVocab, agreementContext);
        ScoreBreakdown breakdown = ComputeBreakdown(targetToken.NormalizedText.AsSpan(), candidate, in scoringContext);
        return new ScoredCandidate<TTag>(candidate, breakdown);
    }

    /// <summary>
    /// Graceful abstention gate (TYP-M11): suppresses forced garbage suggestions on keyboard mash
    /// when Top-1 exceeds <see cref="SpellingScoringWeights.AbstentionMaxEditCost"/> without contextual support.
    /// </summary>
    public bool ShouldAbstain(ScoredCandidate<TTag> topCandidate) =>
        topCandidate.Candidate.EditDistance > _weights.AbstentionMaxEditCost &&
        topCandidate.Breakdown.BigramContext <= 0.01f &&
        topCandidate.Breakdown.TrigramContext <= 0.01f &&
        topCandidate.Breakdown.HeuristicConfidence <= 0.01f &&
        topCandidate.Breakdown.SessionBonus <= 0.01f;

    /// <summary>
    /// Extended abstention gate additionally rejecting severe length-collapse gibberish matches
    /// (e.g., 9-character keyboard mashing mapped to a 2-character function word).
    /// </summary>
    public bool ShouldAbstain(ReadOnlySpan<char> typedWord, ScoredCandidate<TTag> topCandidate)
    {
        if (ShouldAbstain(topCandidate))
            return true;

        string candidateWord = topCandidate.Candidate.Word;
        if (!candidateWord.Contains(' ') &&
            typedWord.Length >= 6 &&
            candidateWord.Length <= typedWord.Length - 4 &&
            topCandidate.Candidate.EditDistance > 1.35f &&
            topCandidate.Breakdown.HeuristicConfidence <= 0.01f)
        {
            return true;
        }

        return false;
    }

    private ScoreBreakdown ComputeBreakdown(
        ReadOnlySpan<char> typedNormalized,
        CorrectionCandidate<TTag> candidate,
        in CandidateScoringContext ctx)
    {
        float editCost = candidate.EditDistance;
        float unigramPrior = Math.Clamp(candidate.Frequency / _weights.MaxUnigramBucket, 0f, 1f);

        (float bigramContext, float trigramContext) = EvaluateNgramContext(candidate.Word, ctx.PrevHash, ctx.NextHash);

        float morphAgreement = _morphScorer is not null && ctx.AgreementContext is { IsUnconstrained: false }
            ? Math.Clamp(_morphScorer.ScoreAgreement(candidate, ctx.AgreementContext), -1f, 1f)
            : 0f;

        float sessionBonus = ctx.SessionVocab is not null && ctx.SessionVocab.ContainsValidWord(candidate.Word)
            ? 1.0f
            : 0f;

        float heuristicConfidence = Math.Clamp(candidate.HeuristicConfidence, 0f, 1f);

        float trajectoryPenalty = _penaltyMatrix is not null && !candidate.Word.Contains(' ')
            ? TrajectorySimilarityScorer.ComputeNormalizedMsd(typedNormalized, candidate.Word.AsSpan(), _penaltyMatrix)
            : 0f;

        float lexicalFeaturePenalty = _morphScorer is not null
            ? Math.Clamp(_morphScorer.ScoreLexicalFeatures(candidate), 0f, 1f)
            : 0f;

        float totalEnergy =
            (_weights.AlphaEdit * editCost) +
            (_weights.AlphaTrajectory * trajectoryPenalty) +
            (_weights.AlphaLexicalFeature * lexicalFeaturePenalty) -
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
            heuristicConfidence,
            trajectoryPenalty,
            lexicalFeaturePenalty);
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
            return EvaluateSplitNgramContext(candidateWord.AsSpan(), prevHash, nextHash);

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
        ulong prevHash,
        ulong nextHash)
    {
        Span<ulong> partHashes = stackalloc ulong[4];
        int partCount = 0;
        int start = 0;

        for (int i = 0; i <= splitPhrase.Length && partCount < 4; i++)
        {
            if (i == splitPhrase.Length || splitPhrase[i] == ' ')
            {
                if (i > start)
                    partHashes[partCount++] = MurmurHash3.Hash(splitPhrase[start..i]);
                start = i + 1;
            }
        }

        if (partCount < 2)
            return (0f, 0f);

        float bigramSum = 0f;
        int bigramCount = 0;

        if (prevHash != 0UL)
        {
            bigramSum += _ngramModel.GetBigramScore(prevHash, partHashes[0]);
            bigramCount++;
        }

        for (int i = 0; i < partCount - 1; i++)
        {
            bigramSum += _ngramModel.GetBigramScore(partHashes[i], partHashes[i + 1]);
            bigramCount++;
        }

        if (nextHash != 0UL)
        {
            bigramSum += _ngramModel.GetBigramScore(partHashes[partCount - 1], nextHash);
            bigramCount++;
        }

        float trigramSum = 0f;
        int trigramCount = 0;

        if (prevHash != 0UL)
        {
            trigramSum += _ngramModel.GetTrigramScore(prevHash, partHashes[0], partHashes[1]);
            trigramCount++;
        }

        for (int i = 0; i < partCount - 2; i++)
        {
            trigramSum += _ngramModel.GetTrigramScore(partHashes[i], partHashes[i + 1], partHashes[i + 2]);
            trigramCount++;
        }

        if (nextHash != 0UL)
        {
            trigramSum += _ngramModel.GetTrigramScore(partHashes[partCount - 2], partHashes[partCount - 1], nextHash);
            trigramCount++;
        }

        float bigramNormalized = bigramCount > 0
            ? (bigramSum / bigramCount) / _weights.MaxNgramByteScore
            : 0f;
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

    private readonly struct CandidateScoringContext(
        ulong prevHash,
        ulong nextHash,
        ISessionVocabularyLayer? sessionVocab,
        IMorphologicalAgreementContext? agreementContext)
    {
        public ulong PrevHash { get; } = prevHash;
        public ulong NextHash { get; } = nextHash;
        public ISessionVocabularyLayer? SessionVocab { get; } = sessionVocab;
        public IMorphologicalAgreementContext? AgreementContext { get; } = agreementContext;
    }
}
