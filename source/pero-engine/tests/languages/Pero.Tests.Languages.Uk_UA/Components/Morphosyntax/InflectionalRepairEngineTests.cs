using System.Text.Json;
using Pero.Core.Identity;
using Pero.Core.Morphology;
using Pero.Core.Resources;
using Pero.Engine.Data.Ngrams;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Languages.Uk_UA.Components.Morphosyntax;

public sealed class InflectionalRepairEngineTests
{
    private readonly MorphologyAgreementProfile _profile;

    public InflectionalRepairEngineTests()
    {
        IResourceProvider provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();
        using Stream? stream = provider.OpenReadAsync("morphology_agreement.json").AsTask().GetAwaiter().GetResult();
        stream.Should().NotBeNull();
        MorphologyAgreementAssetDto dto = JsonSerializer.Deserialize(stream!, UkAssetsJsonContext.Default.MorphologyAgreementAssetDto)!;
        _profile = MorphologyAgreementProfile.FromDto(dto).AssertSuccess();
    }

    [Fact]
    public void GenerateRepairs_FiltersBadArchaicFormsRanksByQualityAndNgramAndPreservesVerbAspect()
    {
        var lexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa)
            .Add("місто", "місто", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Neuter, GrammarNumber.Singular), 28)
            .Add("місті", "місто", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Locative, GrammarGender.Neuter, GrammarNumber.Singular), 24)
            .Add("місту", "місто", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Locative, GrammarGender.Neuter, GrammarNumber.Singular, features: GrammarFeatures.Rare), 5)
            .Add("містє", "місто", new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Locative, GrammarGender.Neuter, GrammarNumber.Singular, features: GrammarFeatures.Bad), 1)
            .Add("читаю", "читати", new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, aspect: GrammarAspect.Imperfective, tense: GrammarTense.Present, person: GrammarPerson.First), 22)
            .Add("читати", "читати", new UkMorphologyTag(PartOfSpeech.Verb, aspect: GrammarAspect.Imperfective), 26)
            .Add("читано", "читати", new UkMorphologyTag(PartOfSpeech.Verb, aspect: GrammarAspect.Imperfective), 8)
            .Add("два", "два", new UkMorphologyTag(PartOfSpeech.Numeral, GrammarCase.Nominative, number: GrammarNumber.Plural), 30)
            .Add("дві", "два", new UkMorphologyTag(PartOfSpeech.Numeral, GrammarCase.Nominative, number: GrammarNumber.Plural), 28);

        using MemoryStream ngramStream = new SyntheticNgramStreamBuilder(LanguageCode.UkUa)
            .AddBigram("великому", "місті", 210)
            .BuildCompressedStream();

        NgramLanguageModel ngrams = NgramLanguageModel.Load(ngramStream, LanguageCode.UkUa).AssertSuccess();
        var engine = new InflectionalRepairEngine(lexicon, ngrams, _profile);

        // 1. Locative noun repair filters out Bad ("містє") and ranks standard "місті" above Rare "місту"
        var locConflict = new AgreementConflict(
            ConflictRelationKind.PrepositionCase,
            SyntacticChunkKind.PrepositionalPhrase,
            0,
            4,
            PartOfSpeech.Noun,
            CaseMask.Locative,
            GenderMask.None,
            NumberMask.Singular,
            AnimacyMask.None,
            PersonMask.None,
            TenseMask.None,
            RequiresInfinitive: false);

        IReadOnlyList<InflectedRepairCandidate> locRepairs = engine.GenerateRepairs(new RepairQuery(
            "місто",
            lexicon.Analyze("місто"),
            locConflict,
            MurmurHash3.Hash("великому"),
            0UL));

        locRepairs.Should().NotBeEmpty();
        locRepairs[0].Form.Should().Be("місті");
        locRepairs.Select(static r => r.Form).Should().NotContain("містє");

        // 2. Infinitive repair prefers "-ти" ("читати") and excludes impersonal "-но" ("читано")
        var infConflict = new AgreementConflict(
            ConflictRelationKind.ModalInfinitiveGovernment,
            SyntacticChunkKind.VerbPhrase,
            0,
            2,
            PartOfSpeech.Verb,
            CaseMask.None,
            GenderMask.None,
            NumberMask.None,
            AnimacyMask.None,
            PersonMask.None,
            TenseMask.None,
            RequiresInfinitive: true);

        IReadOnlyList<InflectedRepairCandidate> infRepairs = engine.GenerateRepairs(new RepairQuery(
            "читаю",
            lexicon.Analyze("читаю"),
            infConflict,
            MurmurHash3.Hash("треба"),
            0UL));

        infRepairs.Should().ContainSingle().Which.Form.Should().Be("читати");

        // 3. Gendered numeral repair ("дві" -> "два" for Masculine noun)
        var numGenderConflict = new AgreementConflict(
            ConflictRelationKind.NumeralGenderAgreement,
            SyntacticChunkKind.NumeralPhrase,
            2,
            0,
            PartOfSpeech.Numeral,
            CaseMask.Nominative,
            GenderMask.Masculine,
            NumberMask.None,
            AnimacyMask.None,
            PersonMask.None,
            TenseMask.None,
            RequiresInfinitive: false);

        IReadOnlyList<InflectedRepairCandidate> numRepairs = engine.GenerateRepairs(new RepairQuery(
            "дві",
            lexicon.Analyze("дві"),
            numGenderConflict,
            0UL,
            MurmurHash3.Hash("столи")));

        numRepairs.Should().ContainSingle().Which.Form.Should().Be("два");
    }
}
