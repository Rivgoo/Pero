using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Text;
using Pero.Engine.Data.Lexicon;
using Pero.Languages.Uk_UA.Components;
using Pero.Languages.Uk_UA.Components.Disambiguation;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Extensions;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Languages.Uk_UA.Morphology;

public sealed class UkrainianMorphologyEnricherTests
{
    [Fact]
    public void Enrich_PopulatesMorphologyAndSessionLayers_AppliesApostropheNormalizationAndUserLexicon()
    {
        var baseLexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa)
            .Add("до", "до", new UkMorphologyTag(PartOfSpeech.Preposition), 30)
            .Add("школи", "школа", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Plural), 20)
            .Add("школи", "школа", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Genitive, GrammarGender.Feminine, GrammarNumber.Singular), 20)
            .Add("м'яч", "м'яч", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular, features: GrammarFeatures.Orthography19), 22);

        var composite = new CompositeLexicon<UkMorphologyTag>(baseLexicon);

        MorphologyAgreementProfile profile = MorphologyAgreementProfile.FromDto(new MorphologyAgreementAssetDto
        {
            PrepositionCases = [new PrepositionCaseRuleDto { Preposition = "до", Cases = [GrammarCase.Genitive] }]
        }).AssertSuccess();

        var enricher = new UkrainianMorphologyEnricher(composite, [new PrepositionCaseDisambiguationRule(profile)]);

        Token[] tokens =
        [
            new("до", "до", TokenKind.Word, new TextSpan(0, 2)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(2, 1)),
            new("школи", "школи", TokenKind.Word, new TextSpan(3, 5)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(8, 1)),
            new("м’яч", "м’яч", TokenKind.Word, new TextSpan(9, 4)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(13, 1)),
            new("Власне", "власне", TokenKind.Word, new TextSpan(14, 6)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(20, 1)),
            new("оов", "оов", TokenKind.Word, new TextSpan(21, 3))
        ];

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceTokens("до школи м’яч Власне оов", tokens);
        var userLexicon = new InMemoryUserLexicon();
        userLexicon.Add("Власне");

        enricher.Enrich(doc, userLexicon);

        Token prepTok = doc.Tokens[0];
        Token schoolTok = doc.Tokens[2];
        Token ballTok = doc.Tokens[4];
        Token userTok = doc.Tokens[6];
        Token oovTok = doc.Tokens[8];

        doc.IsWordKnown(prepTok).Should().BeTrue();
        doc.IsWordKnown(schoolTok).Should().BeTrue();
        doc.IsWordKnown(ballTok).Should().BeTrue("typographic apostrophe must normalize to canonical U+0027 during lookup");
        doc.IsWordKnown(userTok).Should().BeTrue("user-lexicon words must register as known");
        doc.IsWordKnown(oovTok).Should().BeFalse();

        doc.Is(schoolTok, PartOfSpeech.Noun).Should().BeTrue();
        doc.Has(schoolTok, GrammarCase.Genitive).Should().BeTrue();
        doc.Has(schoolTok, GrammarGender.Feminine).Should().BeTrue();
        doc.Has(schoolTok, GrammarNumber.Singular).Should().BeTrue();
        doc.HasFeature(ballTok, GrammarFeatures.Orthography19).Should().BeTrue();
        doc.GetMorphCandidates(schoolTok).Should().ContainSingle();
        doc.GetResolvedMorph(schoolTok).GetUkTag()!.Case.Should().Be(GrammarCase.Genitive);
        doc.GetResolvedMorph(oovTok).GetUkTag().Should().BeNull();

        ISessionVocabularyLayer sessionLayer = doc.Annotations.GetRequiredLayer<ISessionVocabularyLayer>();
        sessionLayer.ValidWordCount.Should().Be(4);
        sessionLayer.ContainsValidWord("м'яч").Should().BeTrue();
        sessionLayer.ContainsValidWord("власне").Should().BeTrue();
        sessionLayer.ContainsValidWord("").Should().BeFalse();
    }
}
