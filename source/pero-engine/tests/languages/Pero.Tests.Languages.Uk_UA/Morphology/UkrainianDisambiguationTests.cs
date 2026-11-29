using System.Text.Json;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Morphology;
using Pero.Languages.Uk_UA.Components.Disambiguation;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Extensions;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Loaders;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Morphology;

internal sealed class DisambiguationCase
{
    public string Name { get; set; } = string.Empty;
    public string Input { get; set; } = string.Empty;
    public string TargetWord { get; set; } = string.Empty;
    public PartOfSpeech ExpectedPos { get; set; }
    public GrammarCase ExpectedCase { get; set; }
    public GrammarNumber ExpectedNumber { get; set; }
    public GrammarGender ExpectedGender { get; set; }
}

internal sealed class DisambiguationSuite
{
    public string Description { get; set; } = string.Empty;
    public List<DisambiguationCase> Cases { get; init; } = [];
}

[Collection(UkrainianEngineCollection.Name)]
public sealed class UkrainianDisambiguationTests(UkrainianEngineFixture fixture)
{
    [Fact]
    public void Inspect_RealUkrainianPhrases_DisambiguatesPrepositionsAndAdjectiveNounAgreement()
    {
        DisambiguationSuite suite = JsonLoader.LoadSingle<DisambiguationSuite>("TestCases/uk-UA/Morphology/UkrainianDisambiguationTests.json");

        foreach (DisambiguationCase testCase in suite.Cases)
        {
            InspectionReport inspected = fixture.Engine.Inspect(
                new InspectionCommand(testCase.Input, LanguageCode.UkUa)).AssertSuccess();

            List<Token> words = inspected.Paragraphs
                .SelectMany(static p => p.Sentences)
                .SelectMany(static s => s.Tokens)
                .Where(t => t.Kind == TokenKind.Word && string.Equals(t.NormalizedText, testCase.TargetWord, StringComparison.Ordinal))
                .ToList();

            words.Should().ContainSingle($"test '{testCase.Name}' target word '{testCase.TargetWord}' must appear once");
            Token target = words[0];

            InspectedTokenMorphology? morph = inspected.TokenMorphology
                .FirstOrDefault(m => m.DocumentIndex == target.DocumentIndex);

            morph.Should().NotBeNull();
            morph!.Resolved.Should().NotBeNull();
            UkMorphologyTag tag = morph.Resolved!.Tag.Should().BeOfType<UkMorphologyTag>().Subject;

            tag.PartOfSpeech.Should().Be(testCase.ExpectedPos, testCase.Name);
            if (testCase.ExpectedCase != GrammarCase.None)
                tag.Case.Should().Be(testCase.ExpectedCase, testCase.Name);
            if (testCase.ExpectedNumber != GrammarNumber.None)
                tag.Number.Should().Be(testCase.ExpectedNumber, testCase.Name);
            if (testCase.ExpectedGender != GrammarGender.None)
                tag.Gender.Should().Be(testCase.ExpectedGender, testCase.Name);
        }
    }

    [Fact]
    public void PrepositionAndAdjectiveRules_FallbackGracefullyWhenNoCandidatesMatchOrContextMissing()
    {
        MorphologyAgreementProfile profile = MorphologyAgreementProfile.FromDto(new MorphologyAgreementAssetDto
        {
            PrepositionCases = [new PrepositionCaseRuleDto { Preposition = "до", Cases = [GrammarCase.Genitive] }]
        }).AssertSuccess();

        var prepRule = new PrepositionCaseDisambiguationRule(profile);
        var adjRule = new AdjectiveNounAgreementDisambiguationRule();

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceWords("до", "школи");
        Sentence sentence = doc.Sentences[0];
        Token prepToken = doc.Tokens[0];
        Token targetToken = doc.Tokens[2];

        var candidates = new List<MorphologicalEntry>
        {
            new("школа", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Plural)),
            new("школа", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Genitive, GrammarGender.Feminine, GrammarNumber.Singular))
        };

        var sentenceCandidates = new Dictionary<int, IReadOnlyList<MorphologicalEntry>>
        {
            [prepToken.DocumentIndex] = [new MorphologicalEntry("до", new UkMorphologyTag(PartOfSpeech.Preposition))],
            [targetToken.DocumentIndex] = candidates
        };

        IReadOnlyList<MorphologicalEntry> prepNarrowed = prepRule.Apply(sentence, targetToken, candidates, sentenceCandidates);
        prepNarrowed.Should().ContainSingle().Which.Tag.As<UkMorphologyTag>().Case.Should().Be(GrammarCase.Genitive);

        // If no candidate matches allowed preposition cases, rule falls back to original candidates safely
        var nonMatchingCandidates = new List<MorphologicalEntry>
        {
            new("один", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative)),
            new("один", new UkMorphologyTag(PartOfSpeech.Verb))
        };
        prepRule.Apply(sentence, targetToken, nonMatchingCandidates, sentenceCandidates).Should().BeSameAs(nonMatchingCandidates);

        // Adjective-Noun rule checks plural indifference on gender & falls back when mismatch
        AnalyzedDocument adjDoc = TestDocumentFactory.FromSingleSentenceWords("нових", "будинків");
        Token adjTok = adjDoc.Tokens[0];
        Token nounTok = adjDoc.Tokens[2];
        var pluralCandidates = new List<MorphologicalEntry>
        {
            new("будинок", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Plural)),
            new("будинок", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Genitive, GrammarGender.Masculine, GrammarNumber.Plural))
        };
        var adjMap = new Dictionary<int, IReadOnlyList<MorphologicalEntry>>
        {
            [adjTok.DocumentIndex] = [new MorphologicalEntry("новий", new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Genitive, number: GrammarNumber.Plural))],
            [nounTok.DocumentIndex] = pluralCandidates
        };

        IReadOnlyList<MorphologicalEntry> adjNarrowed = adjRule.Apply(adjDoc.Sentences[0], nounTok, pluralCandidates, adjMap);
        adjNarrowed.Should().ContainSingle().Which.Tag.As<UkMorphologyTag>().Case.Should().Be(GrammarCase.Genitive);
    }
}
