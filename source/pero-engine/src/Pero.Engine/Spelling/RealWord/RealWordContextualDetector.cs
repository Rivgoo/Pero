using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Spelling.SymSpell;
using Pero.Engine.Structure;
using Pero.Formats.Hashing;

namespace Pero.Engine.Spelling.RealWord;

public readonly record struct RealWordProposal<TTag>(
    ScoredCandidate<TTag> WinningCandidate,
    bool IsSyntacticRuleHit)
    where TTag : MorphologicalTag;

/// <summary>
/// Tier-5 Dual-Gate Real-Word Contextual Error Detector (TYP-I01..TYP-I19, TYP-G09, TYP-K08, TYP-K09).
/// Combines high-precision Gate-A syntactic impossibility rules, Gate-B0 obsolete/rare/substandard low-frequency
/// variant recovery, and a strict Gate-B zero-bigram biomechanical perplexity margin (FPR &lt;= 0.30%).
/// </summary>
public sealed class RealWordContextualDetector<TTag>
    where TTag : MorphologicalTag
{
    private readonly IMorphologicalLexicon<TTag> _lexicon;
    private readonly NgramLanguageModel _ngramModel;
    private readonly VirtualSymSpellEngine<TTag> _symSpell;
    private readonly LogLinearCandidateRanker<TTag> _ranker;
    private readonly IRealWordSyntacticRule<TTag>? _syntacticRule;
    private readonly IMorphologicalContextScorer<TTag>? _morphScorer;
    private readonly RealWordDetectionOptions _options;

    public RealWordContextualDetector(
        IMorphologicalLexicon<TTag> lexicon,
        NgramLanguageModel ngramModel,
        VirtualSymSpellEngine<TTag> symSpell,
        LogLinearCandidateRanker<TTag> ranker,
        IRealWordSyntacticRule<TTag>? syntacticRule = null,
        IMorphologicalContextScorer<TTag>? morphScorer = null,
        RealWordDetectionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(ngramModel);
        ArgumentNullException.ThrowIfNull(symSpell);
        ArgumentNullException.ThrowIfNull(ranker);

        _lexicon = lexicon;
        _ngramModel = ngramModel;
        _symSpell = symSpell;
        _ranker = ranker;
        _syntacticRule = syntacticRule;
        _morphScorer = morphScorer;
        _options = options ?? new RealWordDetectionOptions();
    }

    public bool TryDetect(
        AnalyzedDocument document,
        Token token,
        string normalizedLookupWord,
        out RealWordProposal<TTag> proposal,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(token);

        proposal = default;

        int sentIdx = token.SentenceIndex;
        if ((uint)sentIdx >= (uint)document.Sentences.Count)
            return false;

        Sentence sentence = document.Sentences[sentIdx];
        if (!document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphLayer))
            return false;

        Token? prevSig = sentence.GetPreviousSignificantToken(token);
        Token? nextSig = sentence.GetNextSignificantToken(token);

        // Gate A: High-precision closed-class syntactic impossibility rules
        if (_syntacticRule is not null)
        {
            var ruleOutput = new List<CorrectionCandidate<TTag>>(2);
            var ruleInput = new RealWordRuleInput<TTag>(
                sentence,
                token,
                prevSig,
                nextSig,
                morphLayer,
                _lexicon,
                _ngramModel);

            _syntacticRule.Evaluate(in ruleInput, ruleOutput);
            if (ruleOutput.Count > 0)
            {
                IReadOnlyList<ScoredCandidate<TTag>> rankedRuleHits = _ranker.Rank(document, token, ruleOutput, cancellationToken);
                if (rankedRuleHits.Count > 0 &&
                    !string.Equals(rankedRuleHits[0].Candidate.Word, normalizedLookupWord, StringComparison.Ordinal))
                {
                    proposal = new RealWordProposal<TTag>(rankedRuleHits[0], IsSyntacticRuleHit: true);
                    return true;
                }
            }
        }

        if (_ngramModel.IsEmpty || normalizedLookupWord.Length < 2)
            return false;

        if (!_lexicon.TryGetFrequencyAndTags(normalizedLookupWord.AsSpan(), out byte origFreq, out TTag[] origTags))
            return false;

        var originalCandidate = new CorrectionCandidate<TTag>(
            normalizedLookupWord,
            editDistance: 0f,
            origFreq,
            baseScore: 0f,
            origTags,
            heuristicConfidence: 0f,
            source: "Original");

        float featurePenalty = _morphScorer?.ScoreLexicalFeatures(originalCandidate) ?? 0f;

        ulong prevHash = prevSig is { Kind: TokenKind.Word } ? MurmurHash3.Hash(prevSig.NormalizedText) : 0UL;
        ulong wordHash = MurmurHash3.Hash(normalizedLookupWord);
        ulong nextHash = nextSig is { Kind: TokenKind.Word } ? MurmurHash3.Hash(nextSig.NormalizedText) : 0UL;

        byte biLeft = prevHash != 0UL ? _ngramModel.GetBigramScore(prevHash, wordHash) : (byte)0;
        byte biRight = nextHash != 0UL ? _ngramModel.GetBigramScore(wordHash, nextHash) : (byte)0;
        if (biLeft > 0 || biRight > 0)
            return false;

        // Gate B0: Rare/obsolete/alternative/bad low-frequency variant (or ultra-rare stem-equivalent variant) with a dominant modern twin
        if (origFreq <= 8 &&
            (prevHash != 0UL || nextHash != 0UL) &&
            (featurePenalty >= 0.25f || (origFreq <= 2 && featurePenalty == 0f && _morphScorer is not null)) &&
            TryDetectObsoleteVariant(document, token, originalCandidate, featurePenalty, prevHash, nextHash, out proposal, cancellationToken))
        {
            return true;
        }

        // Gate B: Strict Bidirectional Biomechanical Perplexity Margin Gate
        if (prevHash == 0UL || nextHash == 0UL)
            return false;

        if (IsLikelyMidSentenceProperNoun(token, prevSig))
            return false;

        if (CountWordsInSentence(sentence) < _options.MinSentenceWordCount)
            return false;

        ScoredCandidate<TTag> originalScored = _ranker.ScoreSingleCandidate(document, token, originalCandidate);
        float requiredMargin = featurePenalty >= 0.25f
            ? _options.RareWordEnergyMarginThreshold
            : _options.EnergyMarginThreshold;

        IReadOnlyList<CorrectionCandidate<TTag>> allNeighbors = _symSpell.GetCandidates(normalizedLookupWord, cancellationToken);
        if (allNeighbors.Count == 0)
            return false;

        var tightNeighbors = new List<CorrectionCandidate<TTag>>(4);
        for (int i = 0; i < allNeighbors.Count; i++)
        {
            CorrectionCandidate<TTag> cand = allNeighbors[i];
            if (string.Equals(cand.Word, normalizedLookupWord, StringComparison.Ordinal))
                continue;

            if (cand.EditDistance > _options.MaxBiomechanicalDistance)
                continue;

            ulong candHash = MurmurHash3.Hash(cand.Word);
            byte candTri = _ngramModel.GetTrigramScore(prevHash, candHash, nextHash);
            byte candBiLeft = _ngramModel.GetBigramScore(prevHash, candHash);
            byte candBiRight = _ngramModel.GetBigramScore(candHash, nextHash);

            bool strongContext =
                candTri >= _options.MinTrigramScore ||
                (candBiLeft >= _options.MinLeftBigramScore && candBiRight >= _options.MinRightBigramScore);

            if (strongContext)
                tightNeighbors.Add(cand);
        }

        if (tightNeighbors.Count == 0)
            return false;

        IReadOnlyList<ScoredCandidate<TTag>> rankedNeighbors = _ranker.Rank(document, token, tightNeighbors, cancellationToken);
        if (rankedNeighbors.Count == 0)
            return false;

        ScoredCandidate<TTag> best = rankedNeighbors[0];
        if (best.Breakdown.TotalEnergy <= originalScored.Breakdown.TotalEnergy - requiredMargin)
        {
            proposal = new RealWordProposal<TTag>(best, IsSyntacticRuleHit: false);
            return true;
        }

        return false;
    }

    private bool TryDetectObsoleteVariant(
        AnalyzedDocument document,
        Token token,
        CorrectionCandidate<TTag> originalCandidate,
        float featurePenalty,
        ulong prevHash,
        ulong nextHash,
        out RealWordProposal<TTag> proposal,
        CancellationToken cancellationToken)
    {
        proposal = default;
        string normalizedLookupWord = originalCandidate.Word;
        byte origFreq = originalCandidate.Frequency;

        IReadOnlyList<CorrectionCandidate<TTag>> neighbors = _symSpell.GetCandidates(normalizedLookupWord, cancellationToken);
        if (neighbors.Count == 0)
            return false;

        byte minRequiredContextBigram = featurePenalty >= 0.45f ? (byte)12 : (byte)18;
        byte minModernFreq = featurePenalty >= 0.45f ? (byte)18 : (byte)22;

        var modernMatches = new List<CorrectionCandidate<TTag>>(2);
        for (int i = 0; i < neighbors.Count; i++)
        {
            CorrectionCandidate<TTag> cand = neighbors[i];
            if (cand.EditDistance > 0.35f || cand.Frequency < minModernFreq)
                continue;

            if (_morphScorer is not null && _morphScorer.ScoreLexicalFeatures(cand) > 0.01f)
                continue;

            ulong candHash = MurmurHash3.Hash(cand.Word);
            byte candBiLeft = prevHash != 0UL ? _ngramModel.GetBigramScore(prevHash, candHash) : (byte)0;
            byte candBiRight = nextHash != 0UL ? _ngramModel.GetBigramScore(candHash, nextHash) : (byte)0;

            bool hasContextSupport = candBiLeft >= minRequiredContextBigram || candBiRight >= minRequiredContextBigram;
            bool hasBadContextSupport = featurePenalty >= 0.45f &&
                                        (candBiLeft > 0 || candBiRight > 0) &&
                                        cand.Frequency >= origFreq + 12;

            bool strictObsoleteTwinOverride =
                featurePenalty >= 0.25f &&
                cand.EditDistance <= 0.25f &&
                cand.Frequency >= Math.Max(22, origFreq + 14);

            bool strictBadOverride =
                featurePenalty >= 0.80f &&
                cand.Frequency >= Math.Max(18, origFreq + 10);

            bool zeroFreqEquivalentStemTwin =
                featurePenalty == 0f &&
                origFreq <= 2 &&
                cand.EditDistance <= 0.22f &&
                cand.Frequency >= 25 &&
                cand.Frequency >= origFreq + 18 &&
                _morphScorer is not null &&
                _morphScorer.AreMorphologicallyEquivalent(originalCandidate, cand);

            if (hasContextSupport ||
                hasBadContextSupport ||
                strictObsoleteTwinOverride ||
                strictBadOverride ||
                zeroFreqEquivalentStemTwin)
            {
                modernMatches.Add(cand);
            }
        }

        if (modernMatches.Count == 0)
            return false;

        IReadOnlyList<ScoredCandidate<TTag>> ranked = _ranker.Rank(document, token, modernMatches, cancellationToken);
        if (ranked.Count == 0)
            return false;

        proposal = new RealWordProposal<TTag>(ranked[0], IsSyntacticRuleHit: false);
        return true;
    }

    private static bool IsLikelyMidSentenceProperNoun(Token token, Token? prevSig) =>
        prevSig is not null &&
        token.HasTrait(TokenTraits.StartsUpper) &&
        !token.HasTrait(TokenTraits.AllUpper);

    private static int CountWordsInSentence(Sentence sentence)
    {
        int count = 0;
        for (int i = 0; i < sentence.Tokens.Count; i++)
        {
            if (sentence.Tokens[i].Kind == TokenKind.Word)
                count++;
        }

        return count;
    }
}
