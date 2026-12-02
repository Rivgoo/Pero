using System.Text.Json;
using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Core.Pipeline;
using Pero.Core.Resources;
using Pero.Core.Text;
using Pero.Engine.Lexing;
using Pero.Engine.Normalization;
using Pero.Engine.PreTokenization;
using Pero.Engine.Structure;
using Pero.Engine.Structure.Rules;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Components.Punctuation;
using Pero.Languages.Uk_UA.Components.Segmentation.Rules;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Languages.Uk_UA.Components.Punctuation;

public sealed class UkrainianClauseAndPhraseParserPass3To5Tests
{
    private readonly PunctuationProfile _punctProfile;
    private readonly MorphologyAgreementProfile _morphProfile;
    private readonly UkrainianSegmentationProfile _segProfile;
    private readonly UkrainianMweSignalTagger _tagger;
    private readonly UkrainianClauseAndPhraseParser _parser;

    public UkrainianClauseAndPhraseParserPass3To5Tests()
    {
        IResourceProvider provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();

        using Stream? punctStream = provider.OpenReadAsync("punctuation_rules.json").AsTask().GetAwaiter().GetResult();
        _punctProfile = PunctuationProfile.FromDto(
            JsonSerializer.Deserialize(punctStream!, UkAssetsJsonContext.Default.PunctuationAssetDto)!).AssertSuccess();

        using Stream? morphStream = provider.OpenReadAsync("morphology_agreement.json").AsTask().GetAwaiter().GetResult();
        _morphProfile = MorphologyAgreementProfile.FromDto(
            JsonSerializer.Deserialize(morphStream!, UkAssetsJsonContext.Default.MorphologyAgreementAssetDto)!).AssertSuccess();

        using Stream? segStream = provider.OpenReadAsync("segmentation.json").AsTask().GetAwaiter().GetResult();
        _segProfile = UkrainianSegmentationProfile.FromDto(
            JsonSerializer.Deserialize(segStream!, UkAssetsJsonContext.Default.SegmentationAssetDto)!);

        _tagger = new UkrainianMweSignalTagger(_punctProfile, _morphProfile);
        _parser = new UkrainianClauseAndPhraseParser(_punctProfile, _morphProfile);
    }

    [Fact]
    public void ParseSentence_Pass3GerundialAndParentheticalIslands_DetectsIslandsAndExceptionGuards()
    {
        // Arrange
        var verbPastFem = new UkMorphologyTag(PartOfSpeech.Verb, gender: GrammarGender.Feminine, number: GrammarNumber.Singular, tense: GrammarTense.Past);
        var gerundTag = new UkMorphologyTag(PartOfSpeech.Adverb, aspect: GrammarAspect.Perfective);

        AnalyzedDocument doc = BuildStructuredDocument("Вона сиділа замислившись.");
        var candidates = new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(doc, "Вона").DocumentIndex] = [new UkMorphologyTag(PartOfSpeech.Pronoun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Singular)],
            [FindWord(doc, "сиділа").DocumentIndex] = [verbPastFem],
            [FindWord(doc, "замислившись").DocumentIndex] = [gerundTag]
        };

        // Act
        IUkClauseTopologyLayer layer = RunStageAAndB(doc, candidates);

        // Assert
        IReadOnlyList<PhraseIsland> islands = layer.GetSentenceIslands(0);
        islands.Should().ContainSingle(i => i.Kind == PhraseIslandKind.SingleGerund && i.IsSuppressedByException);
    }

    [Fact]
    public void ParseSentence_Pass4HomogeneousSeriesWithGeneralizingWord_DetectsSeriesAndGeneralizer()
    {
        // Arrange
        var nounNom = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Neuter, GrammarNumber.Singular);
        var pronAll = new UkMorphologyTag(PartOfSpeech.Pronoun, GrammarCase.Nominative, GrammarGender.Neuter, GrammarNumber.Singular);

        AnalyzedDocument doc = BuildStructuredDocument("Усе: небо, гори, ліси.");
        var candidates = new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(doc, "Усе").DocumentIndex] = [pronAll],
            [FindWord(doc, "небо").DocumentIndex] = [nounNom],
            [FindWord(doc, "гори").DocumentIndex] = [nounNom],
            [FindWord(doc, "ліси").DocumentIndex] = [nounNom]
        };

        // Act
        IUkClauseTopologyLayer layer = RunStageAAndB(doc, candidates);

        // Assert
        IReadOnlyList<HomogeneousSeries> series = layer.GetSentenceSeries(0);
        series.Should().ContainSingle();
        series[0].GeneralizingWordPrecedes.Should().BeTrue();
        series[0].MemberStartLocalIndices.Should().HaveCount(3);
    }

    [Fact]
    public void ParseSentence_Pass5EmbeddedSubordinateClause_ClosesSubordinateBeforeMainPredicate()
    {
        // Arrange
        var nounFemNom = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Singular);
        var relAcc = new UkMorphologyTag(PartOfSpeech.Pronoun, GrammarCase.Accusative, GrammarGender.Feminine, GrammarNumber.Singular);
        var pron1Sg = new UkMorphologyTag(PartOfSpeech.Pronoun, GrammarCase.Nominative, number: GrammarNumber.Singular);
        var verbPast = new UkMorphologyTag(PartOfSpeech.Verb, gender: GrammarGender.Masculine, number: GrammarNumber.Singular, tense: GrammarTense.Past);
        var verbPres3Sg = new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, tense: GrammarTense.Present, person: GrammarPerson.Third);

        AnalyzedDocument doc = BuildStructuredDocument("Книга, яку я читав лежить на столі.");
        var candidates = new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(doc, "Книга").DocumentIndex] = [nounFemNom],
            [FindWord(doc, "яку").DocumentIndex] = [relAcc],
            [FindWord(doc, "я").DocumentIndex] = [pron1Sg],
            [FindWord(doc, "читав").DocumentIndex] = [verbPast],
            [FindWord(doc, "лежить").DocumentIndex] = [verbPres3Sg]
        };

        // Act
        IUkClauseTopologyLayer layer = RunStageAAndB(doc, candidates, new Dictionary<int, string>
        {
            [FindWord(doc, "яку").DocumentIndex] = "який"
        });

        // Assert
        IReadOnlyList<ClauseSpan> clauses = layer.GetSentenceClauses(0);
        clauses.Should().HaveCount(2);
        clauses[1].Kind.Should().Be(ClauseKind.Subordinate);
        clauses[1].ParentClauseIndex.Should().Be(0);
        clauses[1].EndTokenLocalIndex.Should().BeLessThan(FindWord(doc, "лежить").DocumentIndex);
    }

    private AnalyzedDocument BuildStructuredDocument(string text)
    {
        var normalizer = new StandardTextNormalizer();
        NormalizedTextResult norm = normalizer.Normalize(new SourceText(text));
        var preTokenizer = new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault());
        IReadOnlyList<TextFragment> fragments = preTokenizer.Scan(norm.NormalizedText);
        var lexer = new UkrainianLexer();
        IReadOnlyList<Token> rawTokens = lexer.Tokenize(fragments);

        var structureBuilder = new HierarchicalDocumentBuilder(
            new StructuralBreakOptions(_segProfile.Terminators, _segProfile.ClosingQuotes),
            [
                new PunctuationBoundaryRule(),
                new DirectSpeechBoundaryRule(_segProfile),
                new ExclamationQuestionBoundaryRule(),
                new EllipsisBoundaryRule(),
                new AbbreviationBoundaryRule(_segProfile)
            ]);

        return structureBuilder.Build(new SourceText(text), norm.NormalizedText, norm.SourceMap, rawTokens, fragments);
    }

    private IUkClauseTopologyLayer RunStageAAndB(
        AnalyzedDocument doc,
        Dictionary<int, UkMorphologyTag[]> tagMap,
        Dictionary<int, string>? lemmas = null)
    {
        var candidates = new IReadOnlyList<MorphologicalEntry>[doc.Tokens.Count];
        var packed = new PackedUkTag[doc.Tokens.Count][];
        var known = new bool[doc.Tokens.Count];
        var flags = new PunctuationTokenFlags[doc.Tokens.Count];
        var mweBySentence = new IReadOnlyList<MweMatch>[doc.Sentences.Count];

        for (int i = 0; i < doc.Tokens.Count; i++)
        {
            if (tagMap.TryGetValue(i, out UkMorphologyTag[]? tags))
            {
                string lemma = lemmas is not null && lemmas.TryGetValue(i, out string? custom)
                    ? custom
                    : doc.Tokens[i].NormalizedText;
                candidates[i] = tags.Select(t => new MorphologicalEntry(lemma, t)).ToArray();
                packed[i] = tags.Select(MorphBitmaskCodec.Pack).ToArray();
            }
            else
            {
                candidates[i] = [];
                packed[i] = [];
            }

            known[i] = true;
        }

        for (int s = 0; s < doc.Sentences.Count; s++)
            mweBySentence[s] = _tagger.TagSentence(doc.Sentences[s], candidates, packed, known, flags);

        return _parser.ParseDocument(doc, flags, mweBySentence, candidates, packed);
    }

    private static Token FindWord(AnalyzedDocument doc, string text) =>
        doc.Tokens.First(t => t.Kind == TokenKind.Word && string.Equals(t.Text, text, StringComparison.Ordinal));
}
