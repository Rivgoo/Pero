using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Morphology;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Kinematics;
using Pero.Engine.Spelling.Penalty;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Spelling.RealWord;
using Pero.Engine.Spelling.Resolvers;
using Pero.Engine.Spelling.SymSpell;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Engine.Spelling;

public sealed class ViterbiAndRealWordEngineTests
{
    [Fact]
    public void ViterbiWordSegmenter_SegmentsThreeWordsHyphensBottomRowAndAnchoredTypos()
    {
        var lexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa)
            .Add("я", "я", new SyntheticMorphologyTag("pron"), 31)
            .Add("не", "не", new SyntheticMorphologyTag("part"), 31)
            .Add("знаю", "знати", new SyntheticMorphologyTag("verb"), 28)
            .Add("по-українськи", "по-українськи", new SyntheticMorphologyTag("adv"), 22)
            .Add("просто-напросто", "просто-напросто", new SyntheticMorphologyTag("adv", "subst"), 14)
            .Add("добрий", "добрий", new SyntheticMorphologyTag("adj"), 26)
            .Add("день", "день", new SyntheticMorphologyTag("noun"), 29)
            .Add("привіт", "привіт", new SyntheticMorphologyTag("intj"), 27)
            .Add("світ", "світ", new SyntheticMorphologyTag("noun"), 28);

        using MemoryStream ngramStream = new SyntheticNgramStreamBuilder(LanguageCode.UkUa)
            .AddBigram("я", "не", 220)
            .AddBigram("не", "знаю", 230)
            .AddBigram("добрий", "день", 240)
            .AddBigram("привіт", "світ", 200)
            .BuildCompressedStream();

        NgramLanguageModel ngrams = NgramLanguageModel.Load(ngramStream, LanguageCode.UkUa).AssertSuccess();
        SafePenaltyMatrix penalty = SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = ['а', 'б', 'в', 'д', 'е', 'з', 'и', 'і', 'й', 'к', 'м', 'н', 'о', 'п', 'р', 'с', 'т', 'у', 'ь', 'ю', 'я', 'ї', '-']
        }).AssertSuccess();

        var symSpell = new VirtualSymSpellEngine<SyntheticMorphologyTag>(lexicon, penalty);
        var segmenter = new ViterbiWordSegmenter<SyntheticMorphologyTag>(
            lexicon,
            ngrams,
            symSpell,
            new HashSet<char> { 'в', 'у', 'з', 'і', 'й', 'а', 'о', 'я', 'є', 'ж', 'б' },
            new HashSet<char> { 'с', 'м', 'и', 'т', 'ь', 'б' });

        var hits = new List<CorrectionCandidate<SyntheticMorphologyTag>>();

        // 1. 3-word run-on ("янезнаю" -> "я не знаю")
        segmenter.CollectExactSegmentations("янезнаю".AsSpan(), new SegmentationContext(0UL, 0UL, 3), hits);
        hits.Select(static c => c.Word).Should().Contain("я не знаю");

        // 2. Missing compound hyphen ("поукраїнськи" -> "по-українськи")
        hits.Clear();
        segmenter.CollectExactSegmentations("поукраїнськи".AsSpan(), new SegmentationContext(0UL, 0UL, 3), hits);
        hits.Select(static c => c.Word).Should().Contain("по-українськи");

        // 3. Bottom-row-as-space bleed ("добриймдень" -> "добрий день")
        hits.Clear();
        segmenter.CollectExactSegmentations("добриймдень".AsSpan(), new SegmentationContext(0UL, 0UL, 3), hits);
        hits.Select(static c => c.Word).Should().Contain("добрий день");

        // 4. Suffix-anchored typo+split ("првитсвіт" -> "привіт світ")
        hits.Clear();
        segmenter.CollectAnchoredTypoSplits("првитсвіт".AsSpan(), hits);
        hits.Select(static c => c.Word).Should().Contain("привіт світ");

        // 5. Prefix-anchored typo+split ("привітсвті" -> "привіт світ")
        hits.Clear();
        segmenter.CollectAnchoredTypoSplits("привітсвті".AsSpan(), hits);
        hits.Select(static c => c.Word).Should().Contain("привіт світ");
    }

    [Fact]
    public void LogLinearCandidateRanker_AppliesTrajectoryMsdFeaturePenaltyAndAbstentionGate()
    {
        SafePenaltyMatrix matrix = SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = ['п', 'р', 'и', 'в', 'і', 'т', 'є'],
            KeyGeometries = new Dictionary<char, KeyboardKeyGeometry>
            {
                ['п'] = new(4.25f, 1f, false, 3),
                ['р'] = new(5.25f, 1f, true, 4),
                ['и'] = new(4.75f, 2f, false, 3),
                ['в'] = new(2.25f, 1f, false, 2),
                ['і'] = new(1.25f, 1f, false, 1),
                ['т'] = new(5.75f, 2f, true, 4),
                ['є'] = new(10.25f, 1f, true, 7)
            }
        }).AssertSuccess();

        var weights = new SpellingScoringWeights { AlphaTrajectory = 0.50f, AlphaLexicalFeature = 0.40f, AbstentionMaxEditCost = 1.85f };
        var scorer = new PenalizingFeatureScorer();
        var ranker = new LogLinearCandidateRanker<SyntheticMorphologyTag>(
            NgramLanguageModel.Empty(LanguageCode.UkUa),
            weights,
            scorer,
            lexicon: null,
            penaltyMatrix: matrix);

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceWords("прівіт");

        var standardClose = new CorrectionCandidate<SyntheticMorphologyTag>(
            "привіт", 0.30f, 20, 0f, [new SyntheticMorphologyTag("intj", "std")]);
        var rareFar = new CorrectionCandidate<SyntheticMorphologyTag>(
            "прєвіт", 0.30f, 20, 0f, [new SyntheticMorphologyTag("intj", "rare")]);

        IReadOnlyList<ScoredCandidate<SyntheticMorphologyTag>> ranked = ranker.Rank(doc, doc.Tokens[0], [rareFar, standardClose]);
        ranked[0].Candidate.Word.Should().Be("привіт");
        ranked[1].Breakdown.LexicalFeaturePenalty.Should().BeApproximately(0.50f, 1e-5f);
        ranked[1].Breakdown.TrajectoryPenalty.Should().BeGreaterThan(ranked[0].Breakdown.TrajectoryPenalty);

        var gibberishHit = new ScoredCandidate<SyntheticMorphologyTag>(
            new CorrectionCandidate<SyntheticMorphologyTag>("щось", 1.95f, 10, 1.5f),
            new ScoreBreakdown(1.95f, 1.95f, 0.3f, 0f, 0f, 0f, 0f, 0f));

        ranker.ShouldAbstain(gibberishHit).Should().BeTrue();
        ranker.ShouldAbstain("прівіт".AsSpan(), ranked[0]).Should().BeFalse();

        // High raw edit count + high corruption ratio gibberish ("аівпаівп" -> "виспіви" at 1.64f) must abstain
        var mashHit = new ScoredCandidate<SyntheticMorphologyTag>(
            new CorrectionCandidate<SyntheticMorphologyTag>("виспіви", 1.64f, 6, 1.4f),
            new ScoreBreakdown(1.40f, 1.64f, 0.19f, 0f, 0f, 0f, 0f, 0f));

        ranker.ShouldAbstain("аівпаівп".AsSpan(), mashHit).Should().BeTrue();
    }

    [Fact]
    public void RealWordContextualDetector_FiresOnGateAAndGateBWhileProtectingCleanText()
    {
        var lexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa)
            .Add("я", "я", new SyntheticMorphologyTag("pron"), 31)
            .Add("на", "на", new SyntheticMorphologyTag("prep"), 31)
            .Add("не", "не", new SyntheticMorphologyTag("part"), 31)
            .Add("знаю", "знати", new SyntheticMorphologyTag("verb"), 28)
            .Add("минулий", "минулий", new SyntheticMorphologyTag("adj"), 24)
            .Add("ріг", "ріг", new SyntheticMorphologyTag("noun", "rare"), 10)
            .Add("рік", "рік", new SyntheticMorphologyTag("noun"), 30)
            .Add("був", "бути", new SyntheticMorphologyTag("verb"), 31);

        using MemoryStream ngramStream = new SyntheticNgramStreamBuilder(LanguageCode.UkUa)
            .AddBigram("минулий", "рік", 220)
            .AddBigram("рік", "був", 200)
            .AddTrigram("минулий", "рік", "був", 240)
            .BuildCompressedStream();

        NgramLanguageModel ngrams = NgramLanguageModel.Load(ngramStream, LanguageCode.UkUa).AssertSuccess();
        SafePenaltyMatrix penalty = SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = ['г', 'к', 'і', 'р', 'н', 'а', 'е'],
            PhoneticPairs = [('г', 'к')],
            PhoneticPairCost = 0.25f
        }).AssertSuccess();

        var symSpell = new VirtualSymSpellEngine<SyntheticMorphologyTag>(lexicon, penalty);
        var ranker = new LogLinearCandidateRanker<SyntheticMorphologyTag>(ngrams, SpellingScoringWeights.Default, new PenalizingFeatureScorer(), lexicon, penalty);
        var detector = new RealWordContextualDetector<SyntheticMorphologyTag>(
            lexicon,
            ngrams,
            symSpell,
            ranker,
            new SimpleNaSyntacticRule(),
            new PenalizingFeatureScorer());

        // Gate B: "минулий ріг був" -> "рік"
        AnalyzedDocument docGateB = TestDocumentFactory.FromSingleSentenceWords("минулий", "ріг", "був");
        docGateB.Annotations.SetLayer<IMorphologyLayer>(new EmptyMorphLayer());
        detector.TryDetect(docGateB, docGateB.Tokens[2], "ріг", out RealWordProposal<SyntheticMorphologyTag> hitB).Should().BeTrue();
        hitB.WinningCandidate.Candidate.Word.Should().Be("рік");
        hitB.IsSyntacticRuleHit.Should().BeFalse();

        // Clean sentence "минулий рік був" -> ZERO false positive!
        AnalyzedDocument cleanDoc = TestDocumentFactory.FromSingleSentenceWords("минулий", "рік", "був");
        cleanDoc.Annotations.SetLayer<IMorphologyLayer>(new EmptyMorphLayer());
        detector.TryDetect(cleanDoc, cleanDoc.Tokens[2], "рік", out _).Should().BeFalse();

        // Gate A: "я на знаю" -> "не"
        AnalyzedDocument docGateA = TestDocumentFactory.FromSingleSentenceWords("я", "на", "знаю");
        docGateA.Annotations.SetLayer<IMorphologyLayer>(new EmptyMorphLayer());
        detector.TryDetect(docGateA, docGateA.Tokens[2], "на", out RealWordProposal<SyntheticMorphologyTag> hitA).Should().BeTrue();
        hitA.WinningCandidate.Candidate.Word.Should().Be("не");
        hitA.IsSyntacticRuleHit.Should().BeTrue();
    }

    [Fact]
    public void RealWordContextualDetector_GateB0_CatchesObsoleteOrEquivalentStemVariantsWithoutFlaggingInflections()
    {
        var lexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa)
            .Add("це", "це", new SyntheticMorphologyTag("pron"), 31)
            .Add("важливе", "важливий", new SyntheticMorphologyTag("adj"), 24)
            .Add("житя", "життя", new SyntheticMorphologyTag("noun", "rare"), 1)
            .Add("життя", "життя", new SyntheticMorphologyTag("noun", ""), 26)
            .Add("рідна", "рідний", new SyntheticMorphologyTag("adj"), 22)
            .Add("украіна", "україна", new SyntheticMorphologyTag("noun", "f:v_naz"), 0)
            .Add("україна", "україна", new SyntheticMorphologyTag("noun", "f:v_naz"), 28)
            .Add("процвітає", "процвітати", new SyntheticMorphologyTag("verb"), 20)
            .Add("о", "о", new SyntheticMorphologyTag("intj"), 24)
            .Add("книго", "книга", new SyntheticMorphologyTag("noun", "f:v_kly"), 0)
            .Add("книга", "книга", new SyntheticMorphologyTag("noun", "f:v_naz"), 28)
            .Add("шо", "шо", new SyntheticMorphologyTag("part", "rare"), 8)
            .Add("що", "що", new SyntheticMorphologyTag("pron", ""), 31)
            .Add("було", "бути", new SyntheticMorphologyTag("verb"), 28);

        using MemoryStream ngramStream = new SyntheticNgramStreamBuilder(LanguageCode.UkUa)
            .AddBigram("шо", "було", 10)
            .BuildCompressedStream();

        NgramLanguageModel ngrams = NgramLanguageModel.Load(ngramStream, LanguageCode.UkUa).AssertSuccess();
        SafePenaltyMatrix penalty = SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = ['а', 'б', 'в', 'г', 'д', 'е', 'ж', 'и', 'і', 'ї', 'к', 'л', 'н', 'о', 'п', 'р', 'т', 'у', 'х', 'ш', 'щ', 'я'],
            CrossOsDiacriticPairs = [('і', 'ї')],
            CrossOsDiacriticPairCost = 0.14f,
            PhoneticPairs = [('а', 'о')],
            PhoneticPairCost = 0.20f
        }).AssertSuccess();

        var scorer = new PenalizingFeatureScorer();
        var symSpell = new VirtualSymSpellEngine<SyntheticMorphologyTag>(lexicon, penalty);
        var ranker = new LogLinearCandidateRanker<SyntheticMorphologyTag>(ngrams, SpellingScoringWeights.Default, scorer, lexicon, penalty);
        var detector = new RealWordContextualDetector<SyntheticMorphologyTag>(lexicon, ngrams, symSpell, ranker, syntacticRule: null, scorer);

        AnalyzedDocument gemDoc = TestDocumentFactory.FromSingleSentenceWords("це", "важливе", "житя");
        gemDoc.Annotations.SetLayer<IMorphologyLayer>(new EmptyMorphLayer());
        detector.TryDetect(gemDoc, gemDoc.Tokens[4], "житя", out RealWordProposal<SyntheticMorphologyTag> gemHit).Should().BeTrue();
        gemHit.WinningCandidate.Candidate.Word.Should().Be("життя");

        AnalyzedDocument diaDoc = TestDocumentFactory.FromSingleSentenceWords("рідна", "украіна", "процвітає");
        diaDoc.Annotations.SetLayer<IMorphologyLayer>(new EmptyMorphLayer());
        detector.TryDetect(diaDoc, diaDoc.Tokens[2], "украіна", out RealWordProposal<SyntheticMorphologyTag> diaHit).Should().BeTrue();
        diaHit.WinningCandidate.Candidate.Word.Should().Be("україна");

        AnalyzedDocument vocDoc = TestDocumentFactory.FromSingleSentenceWords("о", "рідна", "книго");
        vocDoc.Annotations.SetLayer<IMorphologyLayer>(new EmptyMorphLayer());
        detector.TryDetect(vocDoc, vocDoc.Tokens[4], "книго", out _).Should().BeFalse("vocative case inflection must not be replaced by nominative");

        AnalyzedDocument shoDoc = TestDocumentFactory.FromSingleSentenceWords("шо", "це", "було");
        shoDoc.Annotations.SetLayer<IMorphologyLayer>(new EmptyMorphLayer());
        detector.TryDetect(shoDoc, shoDoc.Tokens[0], "шо", out _).Should().BeFalse("colloquial 'шо' exceeds 0.35f edit distance to 'що'");
    }

    private sealed class PenalizingFeatureScorer : IMorphologicalContextScorer<SyntheticMorphologyTag>
    {
        public IMorphologicalAgreementContext? BuildContext(Sentence? sentence, Token targetToken, IMorphologyLayer? morphologyLayer) => null;
        public float ScoreAgreement(CorrectionCandidate<SyntheticMorphologyTag> candidate, IMorphologicalAgreementContext context) => 0f;

        public float ScoreLexicalFeatures(CorrectionCandidate<SyntheticMorphologyTag> candidate)
        {
            for (int i = 0; i < candidate.Tagsets.Count; i++)
            {
                if (candidate.Tagsets[i].Features == "rare")
                    return 0.50f;
            }

            return 0f;
        }

        public bool AreMorphologicallyEquivalent(
            CorrectionCandidate<SyntheticMorphologyTag> original,
            CorrectionCandidate<SyntheticMorphologyTag> replacement)
        {
            for (int i = 0; i < original.Tagsets.Count; i++)
            {
                SyntheticMorphologyTag o = original.Tagsets[i];
                for (int j = 0; j < replacement.Tagsets.Count; j++)
                {
                    SyntheticMorphologyTag r = replacement.Tagsets[j];
                    if (string.Equals(o.PartOfSpeech, r.PartOfSpeech, StringComparison.Ordinal) &&
                        string.Equals(o.Features, r.Features, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    private sealed class SimpleNaSyntacticRule : IRealWordSyntacticRule<SyntheticMorphologyTag>
    {
        public void Evaluate(in RealWordRuleInput<SyntheticMorphologyTag> input, ICollection<CorrectionCandidate<SyntheticMorphologyTag>> destination)
        {
            if (input.TargetToken.NormalizedText == "на" && input.NextSignificant?.NormalizedText == "знаю")
                destination.Add(new CorrectionCandidate<SyntheticMorphologyTag>("не", 0.20f, 31, -0.5f, [], 0.95f, "TestRule"));
        }
    }

    private sealed class EmptyMorphLayer : IMorphologyLayer
    {
        public string LayerId => "test.empty";
        public IReadOnlyList<MorphologicalEntry> GetCandidates(int tokenDocumentIndex) => [];
        public MorphologicalEntry? GetResolved(int tokenDocumentIndex) => null;
        public bool IsKnownWord(int tokenDocumentIndex) => true;
    }
}
