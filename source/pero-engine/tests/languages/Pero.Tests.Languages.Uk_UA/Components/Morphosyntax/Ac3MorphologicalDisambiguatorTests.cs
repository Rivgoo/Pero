using System.Text.Json;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Morphology;
using Pero.Core.Resources;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Components.Spelling.Context;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Languages.Uk_UA.Components.Morphosyntax;

public sealed class Ac3MorphologicalDisambiguatorTests
{
    private readonly MorphologyAgreementProfile _profile;

    public Ac3MorphologicalDisambiguatorTests()
    {
        IResourceProvider provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();
        using Stream? stream = provider.OpenReadAsync("morphology_agreement.json").AsTask().GetAwaiter().GetResult();
        stream.Should().NotBeNull();
        MorphologyAgreementAssetDto dto = JsonSerializer.Deserialize(stream!, UkAssetsJsonContext.Default.MorphologyAgreementAssetDto)!;
        _profile = MorphologyAgreementProfile.FromDto(dto).AssertSuccess();
    }

    [Fact]
    public void DisambiguateSentence_NarrowsBidirectionallyAcrossAmbiguousAdjectiveAndNoun()
    {
        var lexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa);
        var chunker = new UkrainianShallowChunker(_profile);
        var ac3 = new Ac3MorphologicalDisambiguator(_profile, lexicon);

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceWords("нової", "книги");
        var adjGen = new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Genitive, GrammarGender.Feminine, GrammarNumber.Singular);
        var adjDat = new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Dative, GrammarGender.Feminine, GrammarNumber.Singular);
        var adjLoc = new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Locative, GrammarGender.Feminine, GrammarNumber.Singular);

        var nounNomPl = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Plural);
        var nounGenSg = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Genitive, GrammarGender.Feminine, GrammarNumber.Singular);

        var cands = new IReadOnlyList<MorphologicalEntry>[doc.Tokens.Count];
        var packed = new PackedUkTag[doc.Tokens.Count][];
        var resolved = new MorphologicalEntry?[doc.Tokens.Count];
        var known = new bool[doc.Tokens.Count];

        cands[0] = [new("новий", adjDat), new("новий", adjGen), new("новий", adjLoc)];
        packed[0] = [MorphBitmaskCodec.Pack(adjDat), MorphBitmaskCodec.Pack(adjGen), MorphBitmaskCodec.Pack(adjLoc)];
        known[0] = true;

        cands[2] = [new("книга", nounNomPl), new("книга", nounGenSg)];
        packed[2] = [MorphBitmaskCodec.Pack(nounNomPl), MorphBitmaskCodec.Pack(nounGenSg)];
        known[2] = true;

        IReadOnlyList<SyntacticChunk> chunks = chunker.ChunkSentence(doc.Sentences[0], packed, known);
        var constraints = new Dictionary<int, UkrainianAgreementContext>();
        IReadOnlyList<AgreementConflict> conflicts = ac3.DisambiguateSentence(doc.Sentences[0], chunks, cands, packed, resolved, known, constraints);

        conflicts.Should().BeEmpty();
        cands[0].Should().ContainSingle().Which.Tag.Should().Be(adjGen);
        cands[2].Should().ContainSingle().Which.Tag.Should().Be(nounGenSg);
        resolved[0]!.Tag.Should().Be(adjGen);
        resolved[2]!.Tag.Should().Be(nounGenSg);
    }

    [Fact]
    public void DisambiguateSentence_PreservesSoftFallbackInvariantAndAttributesPrepositionalHeadConflict()
    {
        var lexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa);
        var chunker = new UkrainianShallowChunker(_profile);
        var ac3 = new Ac3MorphologicalDisambiguator(_profile, lexicon);

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceWords("у", "великому", "місто");
        var prepTag = new UkMorphologyTag(PartOfSpeech.Preposition);
        var adjDatNeut = new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Dative, GrammarGender.Neuter, GrammarNumber.Singular);
        var adjLocNeut = new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Locative, GrammarGender.Neuter, GrammarNumber.Singular);
        var nounNomNeut = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Neuter, GrammarNumber.Singular);
        var nounAccNeut = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Accusative, GrammarGender.Neuter, GrammarNumber.Singular);

        var cands = new IReadOnlyList<MorphologicalEntry>[doc.Tokens.Count];
        var packed = new PackedUkTag[doc.Tokens.Count][];
        var resolved = new MorphologicalEntry?[doc.Tokens.Count];
        var known = new bool[doc.Tokens.Count];

        cands[0] = [new("у", prepTag)];
        packed[0] = [MorphBitmaskCodec.Pack(prepTag)];
        known[0] = true;

        cands[2] = [new("великий", adjDatNeut), new("великий", adjLocNeut)];
        packed[2] = [MorphBitmaskCodec.Pack(adjDatNeut), MorphBitmaskCodec.Pack(adjLocNeut)];
        known[2] = true;

        cands[4] = [new("місто", nounNomNeut), new("місто", nounAccNeut)];
        packed[4] = [MorphBitmaskCodec.Pack(nounNomNeut), MorphBitmaskCodec.Pack(nounAccNeut)];
        known[4] = true;

        IReadOnlyList<SyntacticChunk> chunks = chunker.ChunkSentence(doc.Sentences[0], packed, known);
        var constraints = new Dictionary<int, UkrainianAgreementContext>();
        IReadOnlyList<AgreementConflict> conflicts = ac3.DisambiguateSentence(doc.Sentences[0], chunks, cands, packed, resolved, known, constraints);

        cands[2].Should().ContainSingle().Which.Tag.Should().Be(adjLocNeut);
        cands[4].Should().NotBeEmpty("soft fallback invariant prohibits emptying candidate domains");

        AgreementConflict conflict = conflicts.Should().ContainSingle().Subject;
        conflict.Relation.Should().Be(ConflictRelationKind.PrepositionCase);
        conflict.CulpritTokenDocIndex.Should().Be(4);
        conflict.ExpectedCases.Should().Be(CaseMask.Locative);
        conflict.ExpectedPos.Should().Be(PartOfSpeech.Noun);
    }

    [Fact]
    public void DisambiguateSentence_EmitsUnifiedBidirectionalSpellCheckConstraintForOovInsidePrepositionalPhrase()
    {
        var lexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa);
        var chunker = new UkrainianShallowChunker(_profile);
        var ac3 = new Ac3MorphologicalDisambiguator(_profile, lexicon);

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceWords("у", "свому", "листі");
        var prepTag = new UkMorphologyTag(PartOfSpeech.Preposition);
        var nounLocMasc = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Locative, GrammarGender.Masculine, GrammarNumber.Singular);

        var cands = new IReadOnlyList<MorphologicalEntry>[doc.Tokens.Count];
        var packed = new PackedUkTag[doc.Tokens.Count][];
        var resolved = new MorphologicalEntry?[doc.Tokens.Count];
        var known = new bool[doc.Tokens.Count];

        cands[0] = [new("у", prepTag)];
        packed[0] = [MorphBitmaskCodec.Pack(prepTag)];
        known[0] = true;

        cands[2] = [];
        packed[2] = [];
        known[2] = false;

        cands[4] = [new("лист", nounLocMasc)];
        packed[4] = [MorphBitmaskCodec.Pack(nounLocMasc)];
        known[4] = true;

        IReadOnlyList<SyntacticChunk> chunks = chunker.ChunkSentence(doc.Sentences[0], packed, known);
        var constraints = new Dictionary<int, UkrainianAgreementContext>();
        ac3.DisambiguateSentence(doc.Sentences[0], chunks, cands, packed, resolved, known, constraints);

        constraints.Should().ContainKey(2);
        UkrainianAgreementContext ctx = constraints[2];
        ctx.ExpectedPos.Should().Be(PartOfSpeech.Adjective);
        ctx.ExpectedCaseMask.Should().Be(CaseMask.Locative);
        ctx.ExpectedGenderMask.Should().Be(GenderMask.Masculine);
        ctx.ExpectedNumberMask.Should().Be(NumberMask.Singular);
    }

    [Fact]
    public void DisambiguateSentence_DetectsSubjectVerbOnAnimatePluralWithSecondaryAccusativeAndProtectsOvs()
    {
        var lexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa);
        var chunker = new UkrainianShallowChunker(_profile);
        var ac3 = new Ac3MorphologicalDisambiguator(_profile, lexicon);

        // 1. "Студенти читає нову книгу" where "студенти" has VESUM secondary Accusative (v_zna:rare)
        AnalyzedDocument svDoc = TestDocumentFactory.FromSingleSentenceWords("Студенти", "читає", "нову", "книгу");
        var studNomPl = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, number: GrammarNumber.Plural, animacy: GrammarAnimacy.Animate);
        var studVocPl = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Vocative, number: GrammarNumber.Plural, animacy: GrammarAnimacy.Animate);
        var studAccPl = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Accusative, number: GrammarNumber.Plural, animacy: GrammarAnimacy.Animate, features: GrammarFeatures.Rare);
        var verb3Sg = new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, aspect: GrammarAspect.Imperfective, tense: GrammarTense.Present, person: GrammarPerson.Third);
        var adjAccFem = new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Accusative, GrammarGender.Feminine, GrammarNumber.Singular);
        var nounAccFem = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Accusative, GrammarGender.Feminine, GrammarNumber.Singular);

        var svCands = new IReadOnlyList<MorphologicalEntry>[svDoc.Tokens.Count];
        var svPacked = new PackedUkTag[svDoc.Tokens.Count][];
        var svResolved = new MorphologicalEntry?[svDoc.Tokens.Count];
        bool[] svKnown = new bool[svDoc.Tokens.Count];

        svCands[0] = [new("студент", studNomPl), new("студент", studVocPl), new("студент", studAccPl)];
        svPacked[0] = [MorphBitmaskCodec.Pack(studNomPl), MorphBitmaskCodec.Pack(studVocPl), MorphBitmaskCodec.Pack(studAccPl)];
        svKnown[0] = true;

        svCands[2] = [new("читати", verb3Sg)];
        svPacked[2] = [MorphBitmaskCodec.Pack(verb3Sg)];
        svKnown[2] = true;

        svCands[4] = [new("новий", adjAccFem)];
        svPacked[4] = [MorphBitmaskCodec.Pack(adjAccFem)];
        svKnown[4] = true;

        svCands[6] = [new("книга", nounAccFem)];
        svPacked[6] = [MorphBitmaskCodec.Pack(nounAccFem)];
        svKnown[6] = true;

        IReadOnlyList<SyntacticChunk> svChunks = chunker.ChunkSentence(svDoc.Sentences[0], svPacked, svKnown, svCands);
        IReadOnlyList<AgreementConflict> svConflicts = ac3.DisambiguateSentence(
            svDoc.Sentences[0], svChunks, svCands, svPacked, svResolved, svKnown, new Dictionary<int, UkrainianAgreementContext>());

        AgreementConflict svConflict = svConflicts.Should().ContainSingle().Subject;
        svConflict.Relation.Should().Be(ConflictRelationKind.SubjectVerbAgreement);
        svConflict.CulpritTokenDocIndex.Should().Be(2);
        svConflict.ExpectedNumbers.Should().Be(NumberMask.Plural);

        // 2. OVS protection: "Воли пасе пастух" ("пастух" post-verbal Nom.Sg agrees with "пасе") -> 0 conflicts
        AnalyzedDocument ovsDoc = TestDocumentFactory.FromSingleSentenceWords("Воли", "пасе", "пастух");
        var oxNomPl = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, number: GrammarNumber.Plural, animacy: GrammarAnimacy.Animate);
        var oxAccPl = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Accusative, number: GrammarNumber.Plural, animacy: GrammarAnimacy.Animate);
        var shepherdNomSg = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular, GrammarAnimacy.Animate);

        var ovsCands = new IReadOnlyList<MorphologicalEntry>[ovsDoc.Tokens.Count];
        var ovsPacked = new PackedUkTag[ovsDoc.Tokens.Count][];
        var ovsResolved = new MorphologicalEntry?[ovsDoc.Tokens.Count];
        bool[] ovsKnown = new bool[ovsDoc.Tokens.Count];

        ovsCands[0] = [new("віл", oxNomPl), new("віл", oxAccPl)];
        ovsPacked[0] = [MorphBitmaskCodec.Pack(oxNomPl), MorphBitmaskCodec.Pack(oxAccPl)];
        ovsKnown[0] = true;

        ovsCands[2] = [new("пасти", verb3Sg)];
        ovsPacked[2] = [MorphBitmaskCodec.Pack(verb3Sg)];
        ovsKnown[2] = true;

        ovsCands[4] = [new("пастух", shepherdNomSg)];
        ovsPacked[4] = [MorphBitmaskCodec.Pack(shepherdNomSg)];
        ovsKnown[4] = true;

        IReadOnlyList<SyntacticChunk> ovsChunks = chunker.ChunkSentence(ovsDoc.Sentences[0], ovsPacked, ovsKnown, ovsCands);
        IReadOnlyList<AgreementConflict> ovsConflicts = ac3.DisambiguateSentence(
            ovsDoc.Sentences[0], ovsChunks, ovsCands, ovsPacked, ovsResolved, ovsKnown, new Dictionary<int, UkrainianAgreementContext>());

        ovsConflicts.Should().BeEmpty();
    }

    [Fact]
    public void DisambiguateSentence_ProtectsDistributiveCoordinationCopularPredicatesParticipialComplementsAndCopularModalAux()
    {
        var lexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa);
        var chunker = new UkrainianShallowChunker(_profile);
        var ac3 = new Ac3MorphologicalDisambiguator(_profile, lexicon);

        // 1. Distributive coordination: "в моральному та релігійному аспектах"
        AnalyzedDocument distDoc = TestDocumentFactory.FromSingleSentenceWords("в", "моральному", "та", "релігійному", "аспектах");
        var prepTag = new UkMorphologyTag(PartOfSpeech.Preposition);
        var adjLocSg = new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Locative, GrammarGender.Masculine, GrammarNumber.Singular);
        var conjTag = new UkMorphologyTag(PartOfSpeech.Conjunction);
        var nounLocPl = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Locative, GrammarGender.Masculine, GrammarNumber.Plural);

        var cands1 = new IReadOnlyList<MorphologicalEntry>[distDoc.Tokens.Count];
        var packed1 = new PackedUkTag[distDoc.Tokens.Count][];
        bool[] known1 = new bool[distDoc.Tokens.Count];
        cands1[0] = [new("в", prepTag)];
        packed1[0] = [MorphBitmaskCodec.Pack(prepTag)];
        known1[0] = true;
        cands1[2] = [new("моральний", adjLocSg)];
        packed1[2] = [MorphBitmaskCodec.Pack(adjLocSg)];
        known1[2] = true;
        cands1[4] = [new("та", conjTag)];
        packed1[4] = [MorphBitmaskCodec.Pack(conjTag)];
        known1[4] = true;
        cands1[6] = [new("релігійний", adjLocSg)];
        packed1[6] = [MorphBitmaskCodec.Pack(adjLocSg)];
        known1[6] = true;
        cands1[8] = [new("аспект", nounLocPl)];
        packed1[8] = [MorphBitmaskCodec.Pack(nounLocPl)];
        known1[8] = true;

        IReadOnlyList<SyntacticChunk> chunks1 = chunker.ChunkSentence(distDoc.Sentences[0], packed1, known1, cands1);
        ac3.DisambiguateSentence(
            distDoc.Sentences[0], chunks1, cands1, packed1, new MorphologicalEntry?[distDoc.Tokens.Count], known1, new Dictionary<int, UkrainianAgreementContext>())
            .Should().BeEmpty();

        // 2. Copular modal auxiliary: "Треба було перевірити"
        AnalyzedDocument modDoc = TestDocumentFactory.FromSingleSentenceWords("Треба", "було");
        var advPred = new UkMorphologyTag(PartOfSpeech.Adverb);
        var copulaPast = new UkMorphologyTag(PartOfSpeech.Verb, gender: GrammarGender.Neuter, number: GrammarNumber.Singular, tense: GrammarTense.Past);

        var cands2 = new IReadOnlyList<MorphologicalEntry>[modDoc.Tokens.Count];
        var packed2 = new PackedUkTag[modDoc.Tokens.Count][];
        bool[] known2 = new bool[modDoc.Tokens.Count];
        cands2[0] = [new("треба", advPred)];
        packed2[0] = [MorphBitmaskCodec.Pack(advPred)];
        known2[0] = true;
        cands2[2] = [new("бути", copulaPast)];
        packed2[2] = [MorphBitmaskCodec.Pack(copulaPast)];
        known2[2] = true;

        IReadOnlyList<SyntacticChunk> chunks2 = chunker.ChunkSentence(modDoc.Sentences[0], packed2, known2, cands2);
        ac3.DisambiguateSentence(
            modDoc.Sentences[0], chunks2, cands2, packed2, new MorphologicalEntry?[modDoc.Tokens.Count], known2, new Dictionary<int, UkrainianAgreementContext>())
            .Should().BeEmpty();
    }
}
