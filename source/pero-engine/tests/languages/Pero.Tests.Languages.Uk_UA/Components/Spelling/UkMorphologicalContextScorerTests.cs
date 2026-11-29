using System.Text.Json;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Resources;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Spelling.Candidates;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Components;
using Pero.Languages.Uk_UA.Components.Spelling.Context;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Languages.Uk_UA.Components.Spelling;

public sealed class UkMorphologicalContextScorerTests
{
    private readonly MorphologyAgreementProfile _profile;
    private readonly UkMorphologicalContextScorer _scorer;

    public UkMorphologicalContextScorerTests()
    {
        IResourceProvider provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();
        using Stream? stream = provider.OpenReadAsync("morphology_agreement.json").AsTask().GetAwaiter().GetResult();
        stream.Should().NotBeNull();

        MorphologyAgreementAssetDto? dto = JsonSerializer.Deserialize(stream!, UkAssetsJsonContext.Default.MorphologyAgreementAssetDto);
        dto.Should().NotBeNull();
        _profile = MorphologyAgreementProfile.FromDto(dto!).AssertSuccess();
        _scorer = new UkMorphologicalContextScorer(_profile);
    }

    [Fact]
    public void BuildContext_RecognizesPrepositionNumeralAdjectiveNounAndFollowupNounCues()
    {
        var fakeLex = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa)
            .Add("до", "до", new UkMorphologyTag(PartOfSpeech.Preposition), 30)
            .Add("два", "два", new UkMorphologyTag(PartOfSpeech.Numeral), 28)
            .Add("великому", "великий", new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Locative, GrammarGender.Neuter, GrammarNumber.Singular), 25)
            .Add("студент", "студент", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular), 24)
            .Add("книгу", "книга", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Accusative, GrammarGender.Feminine, GrammarNumber.Singular), 26);

        var composite = new CompositeLexicon<UkMorphologyTag>(fakeLex);
        var enricher = new UkrainianMorphologyEnricher(composite, []);

        // 1. Preposition -> Case
        AnalyzedDocument prepDoc = TestDocumentFactory.FromSingleSentenceWords("до", "шкли");
        enricher.Enrich(prepDoc);
        var prepCtx = (UkrainianAgreementContext)_scorer.BuildContext(prepDoc.Sentences[0], prepDoc.Tokens[2], prepDoc.Annotations.GetRequiredLayer<IMorphologyLayer>());
        prepCtx.ExpectedCases.Should().Contain(GrammarCase.Genitive);

        // 2. Numeral -> Plural Genitive/Nominative
        AnalyzedDocument numDoc = TestDocumentFactory.FromSingleSentenceWords("два", "будинк");
        enricher.Enrich(numDoc);
        var numCtx = (UkrainianAgreementContext)_scorer.BuildContext(numDoc.Sentences[0], numDoc.Tokens[2], numDoc.Annotations.GetRequiredLayer<IMorphologyLayer>());
        numCtx.ExpectedPos.Should().Be(PartOfSpeech.Noun);
        numCtx.ExpectedNumber.Should().Be(GrammarNumber.Plural);
        numCtx.ExpectedCases.Should().Contain(GrammarCase.Genitive);

        // 3. Preceding Adjective -> Matching Noun
        AnalyzedDocument adjDoc = TestDocumentFactory.FromSingleSentenceWords("великому", "мсті");
        enricher.Enrich(adjDoc);
        var adjCtx = (UkrainianAgreementContext)_scorer.BuildContext(adjDoc.Sentences[0], adjDoc.Tokens[2], adjDoc.Annotations.GetRequiredLayer<IMorphologyLayer>());
        adjCtx.ExpectedPos.Should().Be(PartOfSpeech.Noun);
        adjCtx.ExpectedCases.Should().Contain(GrammarCase.Locative);
        adjCtx.ExpectedGender.Should().Be(GrammarGender.Neuter);

        // 4. Nominative Subject -> Verb
        AnalyzedDocument subjDoc = TestDocumentFactory.FromSingleSentenceWords("студент", "читв");
        enricher.Enrich(subjDoc);
        var subjCtx = (UkrainianAgreementContext)_scorer.BuildContext(subjDoc.Sentences[0], subjDoc.Tokens[2], subjDoc.Annotations.GetRequiredLayer<IMorphologyLayer>());
        subjCtx.ExpectedPos.Should().Be(PartOfSpeech.Verb);
        subjCtx.ExpectedGender.Should().Be(GrammarGender.Masculine);

        // 5. Following Noun -> Preceding Adjective
        AnalyzedDocument followDoc = TestDocumentFactory.FromSingleSentenceWords("цікву", "книгу");
        enricher.Enrich(followDoc);
        var followCtx = (UkrainianAgreementContext)_scorer.BuildContext(followDoc.Sentences[0], followDoc.Tokens[0], followDoc.Annotations.GetRequiredLayer<IMorphologyLayer>());
        followCtx.ExpectedPos.Should().Be(PartOfSpeech.Adjective);
        followCtx.ExpectedCases.Should().Contain(GrammarCase.Accusative);
        followCtx.ExpectedGender.Should().Be(GrammarGender.Feminine);

        // 6. Null context fallback
        _scorer.BuildContext(null, prepDoc.Tokens[0], null).IsUnconstrained.Should().BeTrue();
    }

    [Fact]
    public void ExpandCandidatesAndScoreAgreement_ExpandsCompatibleFormsAndScoresAccurately()
    {
        var nomTag = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Neuter, GrammarNumber.Singular);
        var locTag = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Locative, GrammarGender.Neuter, GrammarNumber.Singular);
        var femLocTag = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Locative, GrammarGender.Feminine, GrammarNumber.Singular);
        var uninflTag = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Uninflected, GrammarGender.Neuter, GrammarNumber.Singular);
        var verbTag = new UkMorphologyTag(PartOfSpeech.Verb);

        var lexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa)
            .Add("місто", "місто", nomTag, 25)
            .Add("місті", "місто", locTag, 22);

        var context = new UkrainianAgreementContext(
            expectedPos: PartOfSpeech.Noun,
            expectedCases: [GrammarCase.Locative],
            expectedGender: GrammarGender.Neuter,
            expectedNumber: GrammarNumber.Singular);

        var seed = new CorrectionCandidate<UkMorphologyTag>("місто", 0.30f, 25, 0.05f, [nomTag], source: "SymSpell");
        var splitSeed = new CorrectionCandidate<UkMorphologyTag>("а б", 0.50f, 15, 0.10f, [], source: "SymSpell.Split");

        IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> expanded = _scorer.ExpandCandidates([seed, splitSeed], context, lexicon);
        expanded.Select(static c => c.Word).Should().Contain("місті");

        float matchingScore = _scorer.ScoreAgreement(
            new CorrectionCandidate<UkMorphologyTag>("місті", 0.4f, 22, 0.1f, [locTag]),
            context);
        float caseMismatchScore = _scorer.ScoreAgreement(seed, context);
        float genderMismatchScore = _scorer.ScoreAgreement(
            new CorrectionCandidate<UkMorphologyTag>("школі", 0.4f, 22, 0.1f, [femLocTag]),
            context);
        float uninflectedScore = _scorer.ScoreAgreement(
            new CorrectionCandidate<UkMorphologyTag>("метро", 0.4f, 22, 0.1f, [uninflTag]),
            context);
        float posMismatchScore = _scorer.ScoreAgreement(
            new CorrectionCandidate<UkMorphologyTag>("читати", 0.4f, 22, 0.1f, [verbTag]),
            context);

        matchingScore.Should().BeApproximately(1.0f, 1e-6f);
        matchingScore.Should().BeGreaterThan(genderMismatchScore);
        genderMismatchScore.Should().BeGreaterThan(caseMismatchScore);
        uninflectedScore.Should().BeApproximately(0f, 1e-6f);
        posMismatchScore.Should().BeApproximately(_profile.PosMismatchPenalty, 1e-6f);

        _scorer.ScoreAgreement(seed, UkrainianAgreementContext.Unconstrained).Should().Be(0f);
    }
}
