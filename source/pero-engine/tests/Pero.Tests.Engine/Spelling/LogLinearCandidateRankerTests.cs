using Pero.Core.Common.Errors;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Core.Text;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Ranking;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Engine.Spelling;

public sealed class LogLinearCandidateRankerTests
{
    [Fact]
    public void SpellingScoringWeights_Validate_RejectsNegativeOrNonFiniteOrZeroDenominators()
    {
        new SpellingScoringWeights().Validate().AssertSuccess();
        (new SpellingScoringWeights { AlphaEdit = -0.1f }).Validate().AssertFailure(ErrorType.Validation);
        (new SpellingScoringWeights { AlphaTrigram = float.NaN }).Validate().AssertFailure(ErrorType.Validation);
        (new SpellingScoringWeights { MaxUnigramBucket = 0f }).Validate().AssertFailure(ErrorType.Validation);
        (new SpellingScoringWeights { MaxNgramByteScore = 0f }).Validate().AssertFailure(ErrorType.Validation);
    }

    [Fact]
    public void Rank_SingleWordCandidate_MatchesClosedFormLogLinearEnergyFormulaExactly()
    {
        using MemoryStream ngramStream = new SyntheticNgramStreamBuilder(LanguageCode.UkUa)
            .AddBigram("у", "місті", 204)
            .AddBigram("місті", "живуть", 102)
            .AddTrigram("у", "місті", "живуть", 255)
            .BuildCompressedStream();

        NgramLanguageModel ngramModel = NgramLanguageModel.Load(ngramStream, LanguageCode.UkUa).AssertSuccess();
        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceWords("у", "мсті", "живуть");
        doc.Annotations.SetLayer<ISessionVocabularyLayer>(new StubSessionVocabLayer("місті"));

        var morphScorer = new StubMorphScorer(rawScore: 1.75f, expandedCandidate: null);
        var lexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa)
            .Add("місті", "місто", new SyntheticMorphologyTag("noun", "v_mis"), 15);

        var weights = new SpellingScoringWeights();
        var ranker = new LogLinearCandidateRanker<SyntheticMorphologyTag>(ngramModel, weights, morphScorer, lexicon);

        var candidate = new CorrectionCandidate<SyntheticMorphologyTag>(
            "місті",
            editDistance: 0.50f,
            frequency: 15,
            baseScore: 0.10f,
            tagsets: [new SyntheticMorphologyTag("noun", "v_mis")],
            heuristicConfidence: 0.80f,
            source: "TestHeuristic");

        IReadOnlyList<ScoredCandidate<SyntheticMorphologyTag>> ranked = ranker.Rank(doc, doc.Tokens[2], [candidate]);

        ranked.Should().ContainSingle();
        ScoreBreakdown actual = ranked[0].Breakdown;

        const float expectedEdit = 0.50f;
        const float expectedUni = 15f / 31.0f;
        const float expectedBi = ((204f + 102f) / 2f) / 255.0f;
        const float expectedTri = 255f / 255.0f;
        const float expectedMorph = 1.0f; // Clamped from 1.75f to [-1, +1]
        const float expectedSession = 1.0f;
        const float expectedHeuristic = 0.80f;

        float expectedEnergy =
            (weights.AlphaEdit * expectedEdit) -
            (weights.AlphaUnigram * expectedUni) -
            (weights.AlphaBigram * expectedBi) -
            (weights.AlphaTrigram * expectedTri) -
            (weights.AlphaMorphology * expectedMorph) -
            (weights.AlphaSession * expectedSession) -
            (weights.AlphaHeuristic * expectedHeuristic);

        actual.EditCost.Should().BeApproximately(expectedEdit, 1e-5f);
        actual.UnigramPrior.Should().BeApproximately(expectedUni, 1e-5f);
        actual.BigramContext.Should().BeApproximately(expectedBi, 1e-5f);
        actual.TrigramContext.Should().BeApproximately(expectedTri, 1e-5f);
        actual.MorphologicalAgreement.Should().BeApproximately(expectedMorph, 1e-5f);
        actual.SessionBonus.Should().BeApproximately(expectedSession, 1e-5f);
        actual.HeuristicConfidence.Should().BeApproximately(expectedHeuristic, 1e-5f);
        actual.TotalEnergy.Should().BeApproximately(expectedEnergy, 1e-5f);
    }

    [Fact]
    public void Rank_SplitPhraseCandidateAndMorphExpansion_EvaluatesSplitNgramsAndDeduplicatesLowestEnergy()
    {
        using MemoryStream ngramStream = new SyntheticNgramStreamBuilder(LanguageCode.UkUa)
            .AddBigram("у", "великому", 120)
            .AddBigram("великому", "місті", 240)
            .AddBigram("місті", "люди", 150)
            .AddTrigram("у", "великому", "місті", 200)
            .AddTrigram("великому", "місті", "люди", 100)
            .BuildCompressedStream();

        NgramLanguageModel ngramModel = NgramLanguageModel.Load(ngramStream, LanguageCode.UkUa).AssertSuccess();
        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceWords("у", "великомумісті", "люди");

        var expandedBetter = new CorrectionCandidate<SyntheticMorphologyTag>(
            "великому місті",
            editDistance: 0.35f,
            frequency: 20,
            baseScore: 0.05f,
            source: "MorphExpansion");

        var scorer = new StubMorphScorer(rawScore: 0.5f, expandedCandidate: expandedBetter);
        var lexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa);
        var weights = new SpellingScoringWeights();
        var ranker = new LogLinearCandidateRanker<SyntheticMorphologyTag>(ngramModel, weights, scorer, lexicon);

        var initialWorse = new CorrectionCandidate<SyntheticMorphologyTag>(
            "великому місті",
            editDistance: 0.85f,
            frequency: 10,
            baseScore: 0.50f,
            source: "SymSpell.Split");

        IReadOnlyList<ScoredCandidate<SyntheticMorphologyTag>> ranked = ranker.Rank(doc, doc.Tokens[2], [initialWorse]);

        ranked.Should().ContainSingle("duplicate words from expansion must deduplicate to lowest energy");
        ranked[0].Candidate.Source.Should().Be("MorphExpansion");

        float expectedBi = ((120f + 240f + 150f) / 3f) / 255.0f;
        float expectedTri = ((200f + 100f) / 2f) / 255.0f;
        ranked[0].Breakdown.BigramContext.Should().BeApproximately(expectedBi, 1e-5f);
        ranked[0].Breakdown.TrigramContext.Should().BeApproximately(expectedTri, 1e-5f);
    }

    private sealed class StubSessionVocabLayer(params string[] words) : ISessionVocabularyLayer
    {
        private readonly HashSet<string> _words = new(words, StringComparer.OrdinalIgnoreCase);

        public string LayerId => "test.session";
        public int ValidWordCount => _words.Count;
        public bool ContainsValidWord(string normalizedWord) => _words.Contains(normalizedWord);
    }

    private sealed class StubAgreementContext : IMorphologicalAgreementContext
    {
        public bool IsUnconstrained => false;
    }

    private sealed class StubMorphScorer(
        float rawScore,
        CorrectionCandidate<SyntheticMorphologyTag>? expandedCandidate)
        : IMorphologicalContextScorer<SyntheticMorphologyTag>
    {
        public IMorphologicalAgreementContext BuildContext(
            Sentence? sentence,
            Token targetToken,
            IMorphologyLayer? morphologyLayer) =>
            new StubAgreementContext();

        public IReadOnlyList<CorrectionCandidate<SyntheticMorphologyTag>> ExpandCandidates(
            IReadOnlyList<CorrectionCandidate<SyntheticMorphologyTag>> initialCandidates,
            IMorphologicalAgreementContext context,
            IMorphologicalLexicon<SyntheticMorphologyTag> lexicon)
        {
            if (expandedCandidate is null)
                return initialCandidates;

            var list = new List<CorrectionCandidate<SyntheticMorphologyTag>>(initialCandidates.Count + 1);
            list.AddRange(initialCandidates);
            list.Add(expandedCandidate.Value);
            return list;
        }

        public float ScoreAgreement(
            CorrectionCandidate<SyntheticMorphologyTag> candidate,
            IMorphologicalAgreementContext context) =>
            rawScore;
    }
}
