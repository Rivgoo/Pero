using System.Text.Json;
using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Core.Resources;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Languages.Uk_UA.Components.Morphosyntax;

public sealed class UkrainianShallowChunkerTests
{
    private readonly MorphologyAgreementProfile _profile;
    private readonly UkrainianShallowChunker _chunker;

    public UkrainianShallowChunkerTests()
    {
        IResourceProvider provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();
        using Stream? stream = provider.OpenReadAsync("morphology_agreement.json").AsTask().GetAwaiter().GetResult();
        stream.Should().NotBeNull();
        MorphologyAgreementAssetDto dto = JsonSerializer.Deserialize(stream!, UkAssetsJsonContext.Default.MorphologyAgreementAssetDto)!;
        _profile = MorphologyAgreementProfile.FromDto(dto).AssertSuccess();
        _chunker = new UkrainianShallowChunker(_profile);
    }

    [Fact]
    public void ChunkSentence_IdentifiesMultiTokenPrepositionalPhraseWithOovModifierAndOovHead()
    {
        AnalyzedDocument doc1 = TestDocumentFactory.FromSingleSentenceWords("у", "свому", "листі");
        PackedUkTag[][] packed1 = new PackedUkTag[doc1.Tokens.Count][];
        bool[] known1 = new bool[doc1.Tokens.Count];

        packed1[0] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Preposition))];
        known1[0] = true;
        packed1[2] = [];
        known1[2] = false;
        packed1[4] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Locative, GrammarGender.Masculine, GrammarNumber.Singular))];
        known1[4] = true;

        IReadOnlyList<SyntacticChunk> chunks1 = _chunker.ChunkSentence(doc1.Sentences[0], packed1, known1);
        chunks1.Should().ContainSingle();
        chunks1[0].Kind.Should().Be(SyntacticChunkKind.PrepositionalPhrase);
        chunks1[0].ContainsOovSlot.Should().BeTrue();
        chunks1[0].OovTokenDocIndex.Should().Be(2);
        chunks1[0].HeadTokenDocIndex.Should().Be(4);
        chunks1[0].ModifierTokenDocIndices.Should().Contain(2);
        chunks1[0].GoverningCaseMask.Should().Be(CaseMask.Locative | CaseMask.Accusative);

        AnalyzedDocument doc2 = TestDocumentFactory.FromSingleSentenceWords("у", "дуже", "великому", "мсті");
        PackedUkTag[][] packed2 = new PackedUkTag[doc2.Tokens.Count][];
        bool[] known2 = new bool[doc2.Tokens.Count];

        packed2[0] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Preposition))];
        known2[0] = true;
        packed2[2] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Adverb))];
        known2[2] = true;
        packed2[4] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Locative, GrammarGender.Neuter, GrammarNumber.Singular))];
        known2[4] = true;
        packed2[6] = [];
        known2[6] = false;

        IReadOnlyList<SyntacticChunk> chunks2 = _chunker.ChunkSentence(doc2.Sentences[0], packed2, known2);
        chunks2.Should().ContainSingle();
        chunks2[0].Kind.Should().Be(SyntacticChunkKind.PrepositionalPhrase);
        chunks2[0].OovTokenDocIndex.Should().Be(6);
        chunks2[0].HeadTokenDocIndex.Should().Be(6);
        chunks2[0].ModifierTokenDocIndices.Should().ContainSingle().Which.Should().Be(4);
    }

    [Fact]
    public void ChunkSentence_AdvancesCompoundNumeralsAndMarksCoordinatedSubjects()
    {
        AnalyzedDocument numDoc = TestDocumentFactory.FromSingleSentenceWords("двадцять", "п'ять", "книг");
        PackedUkTag[][] packedNum = new PackedUkTag[numDoc.Tokens.Count][];
        bool[] knownNum = new bool[numDoc.Tokens.Count];

        packedNum[0] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Numeral))];
        knownNum[0] = true;
        packedNum[2] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Numeral))];
        knownNum[2] = true;
        packedNum[4] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Genitive, number: GrammarNumber.Plural))];
        knownNum[4] = true;

        IReadOnlyList<SyntacticChunk> numChunks = _chunker.ChunkSentence(numDoc.Sentences[0], packedNum, knownNum);
        numChunks.Should().ContainSingle();
        numChunks[0].Kind.Should().Be(SyntacticChunkKind.NumeralPhrase);
        numChunks[0].GovernorTokenDocIndex.Should().Be(2);
        numChunks[0].HeadTokenDocIndex.Should().Be(4);

        AnalyzedDocument coordDoc = TestDocumentFactory.FromSingleSentenceWords("Іван", "і", "Марія", "прийшли");
        PackedUkTag[][] packedCoord = new PackedUkTag[coordDoc.Tokens.Count][];
        bool[] knownCoord = new bool[coordDoc.Tokens.Count];

        packedCoord[0] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular))];
        knownCoord[0] = true;
        packedCoord[2] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Conjunction))];
        knownCoord[2] = true;
        packedCoord[4] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Singular))];
        knownCoord[4] = true;
        packedCoord[6] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Plural, tense: GrammarTense.Past))];
        knownCoord[6] = true;

        IReadOnlyList<SyntacticChunk> coordChunks = _chunker.ChunkSentence(coordDoc.Sentences[0], packedCoord, knownCoord);
        SyntacticChunk vp = coordChunks.Should().ContainSingle(c => c.Kind == SyntacticChunkKind.VerbPhrase).Subject;
        vp.PrecededByCoordinatingConjunction.Should().BeTrue();
    }

    [Fact]
    public void ChunkSentence_MarksCoordinatedModifiersAndStopsPrepositionalRelativePronounHeads()
    {
        AnalyzedDocument coordDoc = TestDocumentFactory.FromSingleSentenceWords("в", "моральному", "та", "релігійному", "аспектах");
        PackedUkTag[][] packedCoord = new PackedUkTag[coordDoc.Tokens.Count][];
        bool[] knownCoord = new bool[coordDoc.Tokens.Count];

        packedCoord[0] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Preposition))];
        knownCoord[0] = true;
        packedCoord[2] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Locative, GrammarGender.Masculine, GrammarNumber.Singular))];
        knownCoord[2] = true;
        packedCoord[4] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Conjunction))];
        knownCoord[4] = true;
        packedCoord[6] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Locative, GrammarGender.Masculine, GrammarNumber.Singular))];
        knownCoord[6] = true;
        packedCoord[8] = [MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Locative, GrammarGender.Masculine, GrammarNumber.Plural))];
        knownCoord[8] = true;

        IReadOnlyList<SyntacticChunk> coordChunks = _chunker.ChunkSentence(coordDoc.Sentences[0], packedCoord, knownCoord);
        coordChunks.Should().ContainSingle();
        coordChunks[0].HasCoordinatedModifiers.Should().BeTrue();
        coordChunks[0].ModifierTokenDocIndices.Should().Equal(2, 6);

        // "у якій студент читає" -> PP stops at "якій" (pronominal head) and "студент читає" forms a VerbPhrase
        AnalyzedDocument relDoc = TestDocumentFactory.FromSingleSentenceWords("у", "якій", "студент", "читає");
        var candsRel = new IReadOnlyList<MorphologicalEntry>[relDoc.Tokens.Count];
        PackedUkTag[][] packedRel = new PackedUkTag[relDoc.Tokens.Count][];
        bool[] knownRel = new bool[relDoc.Tokens.Count];

        var prepTag = new UkMorphologyTag(PartOfSpeech.Preposition);
        var relLocTag = new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Locative, GrammarGender.Feminine, GrammarNumber.Singular);
        var relDatTag = new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Dative, GrammarGender.Feminine, GrammarNumber.Singular);
        var subjTag = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular, GrammarAnimacy.Animate);
        var verbTag = new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, tense: GrammarTense.Present, person: GrammarPerson.Third);

        candsRel[0] = [new("у", prepTag)];
        packedRel[0] = [MorphBitmaskCodec.Pack(prepTag)];
        knownRel[0] = true;

        candsRel[2] = [new("який", relDatTag), new("який", relLocTag)];
        packedRel[2] = [MorphBitmaskCodec.Pack(relDatTag), MorphBitmaskCodec.Pack(relLocTag)];
        knownRel[2] = true;

        candsRel[4] = [new("студент", subjTag)];
        packedRel[4] = [MorphBitmaskCodec.Pack(subjTag)];
        knownRel[4] = true;

        candsRel[6] = [new("читати", verbTag)];
        packedRel[6] = [MorphBitmaskCodec.Pack(verbTag)];
        knownRel[6] = true;

        IReadOnlyList<SyntacticChunk> relChunks = _chunker.ChunkSentence(relDoc.Sentences[0], packedRel, knownRel, candsRel);
        relChunks.Should().HaveCount(2);
        relChunks[0].Kind.Should().Be(SyntacticChunkKind.PrepositionalPhrase);
        relChunks[0].HeadTokenDocIndex.Should().Be(2);
        relChunks[1].Kind.Should().Be(SyntacticChunkKind.VerbPhrase);
        relChunks[1].GovernorTokenDocIndex.Should().Be(4);
        relChunks[1].HeadTokenDocIndex.Should().Be(6);
    }
}
