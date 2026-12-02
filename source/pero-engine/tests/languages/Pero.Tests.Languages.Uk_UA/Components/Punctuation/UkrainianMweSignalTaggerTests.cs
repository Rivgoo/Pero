using System.Text.Json;
using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Core.Resources;
using Pero.Core.Text;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Components.Punctuation;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Languages.Uk_UA.Components.Punctuation;

public sealed class UkrainianMweSignalTaggerTests
{
    private readonly PunctuationProfile _punctProfile;
    private readonly MorphologyAgreementProfile _morphProfile;
    private readonly UkrainianMweSignalTagger _tagger;

    public UkrainianMweSignalTaggerTests()
    {
        IResourceProvider provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();

        using Stream? punctStream = provider.OpenReadAsync("punctuation_rules.json").AsTask().GetAwaiter().GetResult();
        punctStream.Should().NotBeNull();
        PunctuationAssetDto punctDto = JsonSerializer.Deserialize(punctStream!, UkAssetsJsonContext.Default.PunctuationAssetDto)!;
        _punctProfile = PunctuationProfile.FromDto(punctDto).AssertSuccess();

        using Stream? morphStream = provider.OpenReadAsync("morphology_agreement.json").AsTask().GetAwaiter().GetResult();
        morphStream.Should().NotBeNull();
        MorphologyAgreementAssetDto morphDto = JsonSerializer.Deserialize(morphStream!, UkAssetsJsonContext.Default.MorphologyAgreementAssetDto)!;
        _morphProfile = MorphologyAgreementProfile.FromDto(morphDto).AssertSuccess();

        _tagger = new UkrainianMweSignalTagger(_punctProfile, _morphProfile);
    }

    [Fact]
    public void TagSentence_ClassifiesMorphologicalRolesGerundsImperativesVocativesAndOovCorrectly()
    {
        Token[] tokens =
        [
            new("Друже", "друже", TokenKind.Word, new TextSpan(0, 5), traits: TokenTraits.StartsUpper),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(5, 1)),
            new("вийшовши", "вийшовши", TokenKind.Word, new TextSpan(6, 8)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(14, 1)),
            new("читай", "читай", TokenKind.Word, new TextSpan(15, 5)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(20, 1)),
            new("написану", "написану", TokenKind.Word, new TextSpan(21, 8)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(29, 1)),
            new("зроблено", "зроблено", TokenKind.Word, new TextSpan(30, 8)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(38, 1)),
            new("оов", "оов", TokenKind.Word, new TextSpan(39, 3))
        ];

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceTokens("Друже вийшовши читай написану зроблено оов", tokens);
        var cands = new IReadOnlyList<MorphologicalEntry>[doc.Tokens.Count];
        var packed = new PackedUkTag[doc.Tokens.Count][];
        bool[] known = new bool[doc.Tokens.Count];
        var flags = new PunctuationTokenFlags[doc.Tokens.Count];

        var vocTag = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Vocative, GrammarGender.Masculine, GrammarNumber.Singular, GrammarAnimacy.Animate);
        var gerundTag = new UkMorphologyTag(PartOfSpeech.Adverb, aspect: GrammarAspect.Perfective);
        var imprTag = new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, aspect: GrammarAspect.Imperfective, person: GrammarPerson.Second);
        var partTag = new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Accusative, GrammarGender.Feminine, GrammarNumber.Singular);
        var impersTag = new UkMorphologyTag(PartOfSpeech.Verb, aspect: GrammarAspect.Perfective);

        SetWord(0, "друг", vocTag);
        SetWord(2, "вийти", gerundTag);
        SetWord(4, "читати", imprTag);
        SetWord(6, "написаний", partTag);
        SetWord(8, "зробити", impersTag);

        cands[10] = [];
        packed[10] = [];
        known[10] = false;

        _tagger.TagSentence(doc.Sentences[0], cands, packed, known, flags);

        flags[0].HasFlag(PunctuationTokenFlags.IsVocativeStrict | PunctuationTokenFlags.IsVocativePossible).Should().BeTrue();
        flags[2].HasFlag(PunctuationTokenFlags.IsGerund).Should().BeTrue();
        flags[4].HasFlag(PunctuationTokenFlags.IsImperativeCandidate).Should().BeTrue();
        flags[4].HasFlag(PunctuationTokenFlags.IsFiniteVerb).Should().BeFalse();
        flags[6].HasFlag(PunctuationTokenFlags.IsParticiple).Should().BeTrue();
        flags[8].HasFlag(PunctuationTokenFlags.IsPredicativeAdverb | PunctuationTokenFlags.IsStrictModalPredicative).Should().BeTrue();
        flags[8].HasFlag(PunctuationTokenFlags.IsInfinitive).Should().BeFalse();
        flags[10].HasFlag(PunctuationTokenFlags.IsOovToken).Should().BeTrue();

        void SetWord(int idx, string lemma, UkMorphologyTag tag)
        {
            cands[idx] = [new MorphologicalEntry(lemma, tag)];
            packed[idx] = [MorphBitmaskCodec.Pack(tag)];
            known[idx] = true;
        }
    }

    [Fact]
    public void TagSentence_MatchesMwePrefixTrieWithGreedyLongestMatchAndOptionalInternalComma()
    {
        // Tests:
        // 1. "незважаючи на те що" (4 words -> CompoundSubordinator, NOT shorter "незважаючи на")
        // 2. "ні риба, ні м’ясо" (internal comma tolerance + typographic apostrophe normalization)
        // 3. "тому, що" (compound subordinator split by comma)
        const string text = "Незважаючи на те що ні риба, ні м’ясо тому, що складно.";
        Token[] tokens =
        [
            new("Незважаючи", "незважаючи", TokenKind.Word, new TextSpan(0, 10)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(10, 1)),
            new("на", "на", TokenKind.Word, new TextSpan(11, 2)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(13, 1)),
            new("те", "те", TokenKind.Word, new TextSpan(14, 2)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(16, 1)),
            new("що", "що", TokenKind.Word, new TextSpan(17, 2)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(19, 1)),
            new("ні", "ні", TokenKind.Word, new TextSpan(20, 2)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(22, 1)),
            new("риба", "риба", TokenKind.Word, new TextSpan(23, 4)),
            new(",", ",", TokenKind.Punctuation, new TextSpan(27, 1)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(28, 1)),
            new("ні", "ні", TokenKind.Word, new TextSpan(29, 2)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(31, 1)),
            new("м’ясо", "м’ясо", TokenKind.Word, new TextSpan(32, 5)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(37, 1)),
            new("тому", "тому", TokenKind.Word, new TextSpan(38, 4)),
            new(",", ",", TokenKind.Punctuation, new TextSpan(42, 1)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(43, 1)),
            new("що", "що", TokenKind.Word, new TextSpan(44, 2)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(46, 1)),
            new("складно", "складно", TokenKind.Word, new TextSpan(47, 7)),
            new(".", ".", TokenKind.Punctuation, new TextSpan(54, 1))
        ];

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceTokens(text, tokens);
        var cands = new IReadOnlyList<MorphologicalEntry>[doc.Tokens.Count];
        var packed = new PackedUkTag[doc.Tokens.Count][];
        bool[] known = new bool[doc.Tokens.Count];
        Array.Fill(known, true);
        var flags = new PunctuationTokenFlags[doc.Tokens.Count];

        IReadOnlyList<MweMatch> matches = _tagger.TagSentence(doc.Sentences[0], cands, packed, known, flags);

        matches.Should().HaveCount(3);

        matches[0].Kind.Should().Be(MweKind.CompoundSubordinator);
        matches[0].CanonicalPatternId.Should().Be("незважаючи на те що");
        matches[0].StartTokenDocIndex.Should().Be(0);
        matches[0].EndTokenDocIndex.Should().Be(6);
        matches[0].InternalCommaDocIndex.Should().Be(-1);
        flags[0].HasFlag(PunctuationTokenFlags.InsideCompoundSubordinator | PunctuationTokenFlags.IsSubordinatingConjunction).Should().BeTrue();
        flags[6].HasFlag(PunctuationTokenFlags.InsideCompoundSubordinator).Should().BeTrue();

        matches[1].Kind.Should().Be(MweKind.NonCommaIdiom);
        matches[1].CanonicalPatternId.Should().Be("ні риба ні м'ясо");
        matches[1].InternalCommaDocIndex.Should().Be(11);
        flags[8].HasFlag(PunctuationTokenFlags.InsideNonCommaIdiom).Should().BeTrue();
        flags[15].HasFlag(PunctuationTokenFlags.InsideNonCommaIdiom).Should().BeTrue();

        matches[2].Kind.Should().Be(MweKind.CompoundSubordinator);
        matches[2].CanonicalPatternId.Should().Be("тому що");
        matches[2].InternalCommaDocIndex.Should().Be(18);
        flags[17].HasFlag(PunctuationTokenFlags.InsideCompoundSubordinator).Should().BeTrue();
        flags[20].HasFlag(PunctuationTokenFlags.InsideCompoundSubordinator).Should().BeTrue();
    }

    [Fact]
    public void TagSentence_DoesNotFalselyFlagPartialWordsAsMultiWordParenthetical()
    {
        // "на" alone must NOT receive IsParentheticalStrict just because "на жаль" is in StrictParentheticals!
        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceWords("на", "столі");
        var cands = new IReadOnlyList<MorphologicalEntry>[doc.Tokens.Count];
        var packed = new PackedUkTag[doc.Tokens.Count][];
        bool[] known = [true, false, true];
        var flags = new PunctuationTokenFlags[doc.Tokens.Count];

        IReadOnlyList<MweMatch> matches = _tagger.TagSentence(doc.Sentences[0], cands, packed, known, flags);

        matches.Should().BeEmpty();
        flags[0].HasFlag(PunctuationTokenFlags.IsParentheticalStrict).Should().BeFalse();
    }
}
