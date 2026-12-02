using System.Text.Json;
using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Core.Pipeline;
using Pero.Core.Resources;
using Pero.Core.Text;
using Pero.Engine.Lexing;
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
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Languages.Uk_UA.Components.Punctuation;

public sealed class UkrainianClauseAndPhraseParserPass1And2Tests
{
    private readonly PunctuationProfile _punctProfile;
    private readonly MorphologyAgreementProfile _morphProfile;
    private readonly UkrainianSegmentationProfile _segProfile;
    private readonly UkrainianMweSignalTagger _tagger;
    private readonly UkrainianClauseAndPhraseParser _parser;

    public UkrainianClauseAndPhraseParserPass1And2Tests()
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
    public void Pass1_NestedQuotesAndParens_AssignsExactNestingDepthAndEnclosingDelimiterKinds()
    {
        const string input = "Він сказав: «Це мій “Кобзар” (видання [2020] року)».";
        AnalyzedDocument doc = BuildRealStructuredDocument(input);
        IUkClauseTopologyLayer layer = RunStageAAndB(doc, new Dictionary<int, UkMorphologyTag[]>());

        IReadOnlyList<DelimiterPairSpan> tree = layer.GetSentenceDelimiterTree(0);
        tree.Should().HaveCount(4);
        tree[0].Kind.Should().Be(DelimiterKind.OuterQuote);
        tree[0].NestingDepth.Should().Be(1);
        tree[1].Kind.Should().Be(DelimiterKind.InnerQuote);
        tree[1].NestingDepth.Should().Be(2);
        tree[2].Kind.Should().Be(DelimiterKind.RoundParen);
        tree[2].NestingDepth.Should().Be(2);
        tree[3].Kind.Should().Be(DelimiterKind.SquareBracket);
        tree[3].NestingDepth.Should().Be(3);

        Token kobzar = FindWord(doc, "Кобзар");
        Token vydannya = FindWord(doc, "видання");
        Token year2020 = doc.Tokens.First(t => t.Text == "2020");
        Token vin = FindWord(doc, "Він");

        layer.GetTokenDelimiterContext(vin.DocumentIndex).NestingDepth.Should().Be(0);
        layer.GetTokenDelimiterContext(vin.DocumentIndex).EnclosingKind.Should().Be(DelimiterKind.None);

        TokenDelimiterContext kobzarCtx = layer.GetTokenDelimiterContext(kobzar.DocumentIndex);
        kobzarCtx.NestingDepth.Should().Be(2);
        kobzarCtx.EnclosingKind.Should().Be(DelimiterKind.InnerQuote);
        layer.GetTokenFlags(kobzar.DocumentIndex).HasFlag(PunctuationTokenFlags.IsInsideQuotes).Should().BeTrue();
        layer.GetTokenFlags(kobzar.DocumentIndex).HasFlag(PunctuationTokenFlags.IsInsideParentheses).Should().BeFalse();

        TokenDelimiterContext vydCtx = layer.GetTokenDelimiterContext(vydannya.DocumentIndex);
        vydCtx.NestingDepth.Should().Be(2);
        vydCtx.EnclosingKind.Should().Be(DelimiterKind.RoundParen);
        layer.GetTokenFlags(vydannya.DocumentIndex).HasFlag(PunctuationTokenFlags.IsInsideQuotes | PunctuationTokenFlags.IsInsideParentheses).Should().BeTrue();

        TokenDelimiterContext yearCtx = layer.GetTokenDelimiterContext(year2020.DocumentIndex);
        yearCtx.NestingDepth.Should().Be(3);
        yearCtx.EnclosingKind.Should().Be(DelimiterKind.SquareBracket);
    }

    [Fact]
    public void Pass1_MultiSentenceQuoteInParagraph_PropagatesOuterQuoteEnclosureAcrossSentences()
    {
        const string input = "Він вигукнув: «Стій! Куди ти йдеш? Повернися!». І побіг.";
        AnalyzedDocument doc = BuildRealStructuredDocument(input);
        doc.Sentences.Should().HaveCount(4);

        IUkClauseTopologyLayer layer = RunStageAAndB(doc, new Dictionary<int, UkMorphologyTag[]>());

        // Middle sentence " Куди ти йдеш?" contains no quote chars of its own, yet sits inside OuterQuote!
        Token kudy = FindWord(doc, "Куди");
        TokenDelimiterContext kudyCtx = layer.GetTokenDelimiterContext(kudy.DocumentIndex);
        kudyCtx.NestingDepth.Should().Be(1);
        kudyCtx.EnclosingKind.Should().Be(DelimiterKind.OuterQuote);
        kudyCtx.EnclosingPairIndex.Should().Be(0);

        DelimiterPairSpan span = layer.GetSentenceDelimiterTree(1)[0];
        span.IsMultiSentence.Should().BeTrue();
        span.IsBalanced.Should().BeTrue();
        span.OpenSentenceIndex.Should().Be(0);
        span.CloseSentenceIndex.Should().Be(2);

        // Sentence 3 (" І побіг.") is outside the closed quote
        Token pobig = FindWord(doc, "побіг");
        layer.GetTokenDelimiterContext(pobig.DocumentIndex).NestingDepth.Should().Be(0);
        layer.GetTokenDelimiterContext(pobig.DocumentIndex).EnclosingKind.Should().Be(DelimiterKind.None);
    }

    [Fact]
    public void Pass1_MasksProtectedEntitiesAndExemptsRubricationListMarkers()
    {
        const string input =
            "Див. https://example.com/a_(b) та <span id=\"1\">тег</span>; варіанти: а) перший; б) другий (п. 1).";
        AnalyzedDocument doc = BuildRealStructuredDocument(input);
        IUkClauseTopologyLayer layer = RunStageAAndB(doc, new Dictionary<int, UkMorphologyTag[]>());

        foreach (Token tok in doc.Tokens.Where(static t => t.Kind == TokenKind.ProtectedEntity))
        {
            layer.GetTokenDelimiterContext(tok.DocumentIndex).IsProtectedAtom.Should().BeTrue();
            layer.GetTokenFlags(tok.DocumentIndex).HasFlag(PunctuationTokenFlags.IsInsideProtectedEntity).Should().BeTrue();
        }

        // Rubrication markers "а)" and "б)" must NOT emit unbalanced close parens, while "(п. 1)" IS balanced!
        IReadOnlyList<DelimiterPairSpan> tree = layer.GetParagraphDelimiterTree(0);
        tree.Should().ContainSingle();
        tree[0].IsBalanced.Should().BeTrue();
        tree[0].Kind.Should().Be(DelimiterKind.RoundParen);

        Token markerA = FindWord(doc, "а");
        Token markerB = FindWord(doc, "б");
        layer.GetTokenFlags(markerA.DocumentIndex).HasFlag(PunctuationTokenFlags.IsListRubricMarker).Should().BeTrue();
        layer.GetTokenFlags(markerB.DocumentIndex).HasFlag(PunctuationTokenFlags.IsListRubricMarker).Should().BeTrue();
    }

    [Fact]
    public void Pass1_IsolatesUnbalancedOpenersAndHandlesReversedAndMixedQuotes()
    {
        const string input = "Він сказав »Привіт« і «Слово\" та (незакрите. Нове речення.";
        AnalyzedDocument doc = BuildRealStructuredDocument(input);
        IUkClauseTopologyLayer layer = RunStageAAndB(doc, new Dictionary<int, UkMorphologyTag[]>());

        IReadOnlyList<DelimiterPairSpan> paraTree = layer.GetParagraphDelimiterTree(0);
        paraTree.Should().HaveCount(3);
        paraTree.Count(static p => p.IsBalanced && p.IsReversedOrMismatched).Should().Be(2);
        paraTree.Count(static p => !p.IsBalanced && p.Kind == DelimiterKind.RoundParen).Should().Be(1);

        // Because '(' was unbalanced, tokens after it must NOT be poisoned with NestingDepth == 1
        Token nove = FindWord(doc, "Нове");
        layer.GetTokenDelimiterContext(nove.DocumentIndex).NestingDepth.Should().Be(0);
    }

    [Fact]
    public void Pass2_DistinguishesCompoundPredicatesFromCoordinatedClausesViaSubjectVerbUnification()
    {
        var pronMasc = new UkMorphologyTag(PartOfSpeech.Pronoun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular);
        var verbPastMasc = new UkMorphologyTag(PartOfSpeech.Verb, gender: GrammarGender.Masculine, number: GrammarNumber.Singular, tense: GrammarTense.Past);
        var verbPastPl = new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Plural, tense: GrammarTense.Past);
        var nounDoorNomPl = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, number: GrammarNumber.Plural);
        var conjTag = new UkMorphologyTag(PartOfSpeech.Conjunction);

        // 1. Compound predicates sharing same Subject: "Він зайшов і сів."
        AnalyzedDocument simpleDoc = BuildRealStructuredDocument("Він зайшов і сів.");
        IUkClauseTopologyLayer simpleLayer = RunStageAAndB(simpleDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(simpleDoc, "Він").DocumentIndex] = [pronMasc],
            [FindWord(simpleDoc, "зайшов").DocumentIndex] = [verbPastMasc],
            [FindWord(simpleDoc, "і").DocumentIndex] = [conjTag],
            [FindWord(simpleDoc, "сів").DocumentIndex] = [verbPastMasc]
        });

        IReadOnlyList<PredicateNucleus> simpleNuclei = simpleLayer.GetSentencePredicateNuclei(0);
        simpleNuclei.Should().HaveCount(2);
        simpleNuclei[0].SubjectTokenDocIndex.Should().Be(FindWord(simpleDoc, "Він").DocumentIndex);
        simpleNuclei[1].CoordinatedWithNucleusIndex.Should().Be(0);
        simpleNuclei[1].SharesSubjectWithPrevious.Should().BeTrue();
        simpleNuclei[1].SubjectTokenDocIndex.Should().Be(FindWord(simpleDoc, "Він").DocumentIndex);

        // 2. Two distinct coordinated clauses: "Він зайшов і двері зачинилися."
        AnalyzedDocument compoundDoc = BuildRealStructuredDocument("Він зайшов і двері зачинилися.");
        IUkClauseTopologyLayer compoundLayer = RunStageAAndB(compoundDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(compoundDoc, "Він").DocumentIndex] = [pronMasc],
            [FindWord(compoundDoc, "зайшов").DocumentIndex] = [verbPastMasc],
            [FindWord(compoundDoc, "і").DocumentIndex] = [conjTag],
            [FindWord(compoundDoc, "двері").DocumentIndex] = [nounDoorNomPl],
            [FindWord(compoundDoc, "зачинилися").DocumentIndex] = [verbPastPl]
        });

        IReadOnlyList<PredicateNucleus> compoundNuclei = compoundLayer.GetSentencePredicateNuclei(0);
        compoundNuclei.Should().HaveCount(2);
        compoundNuclei[0].SubjectTokenDocIndex.Should().Be(FindWord(compoundDoc, "Він").DocumentIndex);
        compoundNuclei[1].SubjectTokenDocIndex.Should().Be(FindWord(compoundDoc, "двері").DocumentIndex);
        compoundNuclei[1].SharesSubjectWithPrevious.Should().BeFalse();
        compoundNuclei[1].CoordinatedWithNucleusIndex.Should().Be(-1);

        // 3. Compound predicates bridging an embedded balanced parenthetical: "Він зайшов (ненадовго) і сів."
        AnalyzedDocument parenDoc = BuildRealStructuredDocument("Він зайшов (ненадовго) і сів.");
        IUkClauseTopologyLayer parenLayer = RunStageAAndB(parenDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(parenDoc, "Він").DocumentIndex] = [pronMasc],
            [FindWord(parenDoc, "зайшов").DocumentIndex] = [verbPastMasc],
            [FindWord(parenDoc, "ненадовго").DocumentIndex] = [new UkMorphologyTag(PartOfSpeech.Adverb)],
            [FindWord(parenDoc, "і").DocumentIndex] = [conjTag],
            [FindWord(parenDoc, "сів").DocumentIndex] = [verbPastMasc]
        });

        IReadOnlyList<PredicateNucleus> parenNuclei = parenLayer.GetSentencePredicateNuclei(0);
        parenNuclei.Should().HaveCount(2);
        parenNuclei[1].SharesSubjectWithPrevious.Should().BeTrue();
        parenNuclei[1].CoordinatedWithNucleusIndex.Should().Be(0);
    }

    [Fact]
    public void Pass2_IdentifiesModalPredicativesAnalyticalFutureStateAdverbsAndSuppressesMannerAdverb()
    {
        var pronMasc = new UkMorphologyTag(PartOfSpeech.Pronoun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular);
        var advTag = new UkMorphologyTag(PartOfSpeech.Adverb);
        var verbPastNeut = new UkMorphologyTag(PartOfSpeech.Verb, gender: GrammarGender.Neuter, number: GrammarNumber.Singular, tense: GrammarTense.Past);
        var verbFut3Sg = new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, tense: GrammarTense.Future, person: GrammarPerson.Third);
        var verbPastMasc = new UkMorphologyTag(PartOfSpeech.Verb, gender: GrammarGender.Masculine, number: GrammarNumber.Singular, tense: GrammarTense.Past);
        var verbInf = new UkMorphologyTag(PartOfSpeech.Verb, aspect: GrammarAspect.Perfective);

        // 1. Modal + Copula + Infinitive ("Нам треба було ретельно перевірити.") -> 1 PredicativeAdverb nucleus
        AnalyzedDocument modalDoc = BuildRealStructuredDocument("Нам треба було ретельно перевірити.");
        IUkClauseTopologyLayer modalLayer = RunStageAAndB(modalDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(modalDoc, "Нам").DocumentIndex] = [new UkMorphologyTag(PartOfSpeech.Pronoun, GrammarCase.Dative, number: GrammarNumber.Plural)],
            [FindWord(modalDoc, "треба").DocumentIndex] = [advTag],
            [FindWord(modalDoc, "було").DocumentIndex] = [verbPastNeut],
            [FindWord(modalDoc, "ретельно").DocumentIndex] = [advTag],
            [FindWord(modalDoc, "перевірити").DocumentIndex] = [verbInf]
        }, lemmas: new Dictionary<int, string>
        {
            [FindWord(modalDoc, "було").DocumentIndex] = "бути"
        });

        PredicateNucleus modalNuc = modalLayer.GetSentencePredicateNuclei(0).Should().ContainSingle().Subject;
        modalNuc.Kind.Should().Be(PredicateNucleusKind.PredicativeAdverb);
        modalNuc.HeadTokenDocIndex.Should().Be(FindWord(modalDoc, "треба").DocumentIndex);
        modalNuc.AuxiliaryTokenDocIndex.Should().Be(FindWord(modalDoc, "було").DocumentIndex);
        modalNuc.SpanEndTokenDocIndex.Should().Be(FindWord(modalDoc, "перевірити").DocumentIndex);

        // 2. Analytical future ("Він буде читати.") -> 1 FiniteVerb nucleus
        AnalyzedDocument futDoc = BuildRealStructuredDocument("Він буде читати.");
        IUkClauseTopologyLayer futLayer = RunStageAAndB(futDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(futDoc, "Він").DocumentIndex] = [pronMasc],
            [FindWord(futDoc, "буде").DocumentIndex] = [verbFut3Sg],
            [FindWord(futDoc, "читати").DocumentIndex] = [verbInf]
        }, lemmas: new Dictionary<int, string>
        {
            [FindWord(futDoc, "буде").DocumentIndex] = "бути"
        });

        PredicateNucleus futNuc = futLayer.GetSentencePredicateNuclei(0).Should().ContainSingle().Subject;
        futNuc.Kind.Should().Be(PredicateNucleusKind.FiniteVerb);
        futNuc.AuxiliaryTokenDocIndex.Should().Be(FindWord(futDoc, "буде").DocumentIndex);
        futNuc.HeadTokenDocIndex.Should().Be(FindWord(futDoc, "читати").DocumentIndex);
        futNuc.SubjectTokenDocIndex.Should().Be(FindWord(futDoc, "Він").DocumentIndex);

        // 3. State predicative alone ("Надворі тихо.") vs manner adverb modifying finite verb ("Він тихо зайшов.")
        AnalyzedDocument stateDoc = BuildRealStructuredDocument("Надворі тихо.");
        IUkClauseTopologyLayer stateLayer = RunStageAAndB(stateDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(stateDoc, "Надворі").DocumentIndex] = [advTag],
            [FindWord(stateDoc, "тихо").DocumentIndex] = [advTag]
        });
        stateLayer.GetSentencePredicateNuclei(0).Should().ContainSingle()
            .Which.Kind.Should().Be(PredicateNucleusKind.PredicativeAdverb);

        AnalyzedDocument mannerDoc = BuildRealStructuredDocument("Він тихо зайшов.");
        IUkClauseTopologyLayer mannerLayer = RunStageAAndB(mannerDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(mannerDoc, "Він").DocumentIndex] = [pronMasc],
            [FindWord(mannerDoc, "тихо").DocumentIndex] = [advTag],
            [FindWord(mannerDoc, "зайшов").DocumentIndex] = [verbPastMasc]
        });
        mannerLayer.GetSentencePredicateNuclei(0).Should().ContainSingle()
            .Which.HeadTokenDocIndex.Should().Be(FindWord(mannerDoc, "зайшов").DocumentIndex);
    }

    [Fact]
    public void Pass2_IdentifiesZeroCopulaNominalAndInfinitiveEquationsAndExcludesIdiomVerbsAndIsolatedParentheticals()
    {
        var nounNom = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular);
        var nounFemNom = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Singular);
        var nounGen = new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Genitive, GrammarGender.Feminine, GrammarNumber.Singular);
        var pronTag = new UkMorphologyTag(PartOfSpeech.Pronoun, GrammarCase.Nominative, GrammarGender.Neuter, GrammarNumber.Singular);
        var verbInf = new UkMorphologyTag(PartOfSpeech.Verb, aspect: GrammarAspect.Imperfective);
        var verbImpr = new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, person: GrammarPerson.Second);
        var verbPres2Sg = new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, tense: GrammarTense.Present, person: GrammarPerson.Second);
        var verbPres3Sg = new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, tense: GrammarTense.Present, person: GrammarPerson.Third);
        var verbFut3Sg = new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, tense: GrammarTense.Future, person: GrammarPerson.Third);
        var conjTag = new UkMorphologyTag(PartOfSpeech.Conjunction);

        // 1. "Поезія — це завжди неповторність."
        AnalyzedDocument tseDoc = BuildRealStructuredDocument("Поезія — це завжди неповторність.");
        IUkClauseTopologyLayer tseLayer = RunStageAAndB(tseDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(tseDoc, "Поезія").DocumentIndex] = [nounFemNom],
            [FindWord(tseDoc, "це").DocumentIndex] = [pronTag],
            [FindWord(tseDoc, "завжди").DocumentIndex] = [new UkMorphologyTag(PartOfSpeech.Adverb)],
            [FindWord(tseDoc, "неповторність").DocumentIndex] = [nounFemNom]
        });

        PredicateNucleus tseNuc = tseLayer.GetSentencePredicateNuclei(0).Should().ContainSingle().Subject;
        tseNuc.Kind.Should().Be(PredicateNucleusKind.ZeroCopulaNominal);
        tseNuc.SubjectTokenDocIndex.Should().Be(FindWord(tseDoc, "Поезія").DocumentIndex);
        tseNuc.AuxiliaryTokenDocIndex.Should().Be(FindWord(tseDoc, "це").DocumentIndex);
        tseNuc.HeadTokenDocIndex.Should().Be(FindWord(tseDoc, "неповторність").DocumentIndex);

        // 2. "Життя прожити — не поле перейти."
        AnalyzedDocument infEqDoc = BuildRealStructuredDocument("Життя прожити — не поле перейти.");
        IUkClauseTopologyLayer infEqLayer = RunStageAAndB(infEqDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(infEqDoc, "Життя").DocumentIndex] = [new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Accusative, GrammarGender.Neuter, GrammarNumber.Singular)],
            [FindWord(infEqDoc, "прожити").DocumentIndex] = [verbInf],
            [FindWord(infEqDoc, "не").DocumentIndex] = [new UkMorphologyTag(PartOfSpeech.Particle)],
            [FindWord(infEqDoc, "поле").DocumentIndex] = [new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Accusative, GrammarGender.Neuter, GrammarNumber.Singular)],
            [FindWord(infEqDoc, "перейти").DocumentIndex] = [verbInf]
        });

        PredicateNucleus infEqNuc = infEqLayer.GetSentencePredicateNuclei(0).Should().ContainSingle().Subject;
        infEqNuc.Kind.Should().Be(PredicateNucleusKind.ZeroCopulaInfinitive);
        infEqNuc.SubjectTokenDocIndex.Should().Be(FindWord(infEqDoc, "прожити").DocumentIndex);
        infEqNuc.HeadTokenDocIndex.Should().Be(FindWord(infEqDoc, "перейти").DocumentIndex);

        // 3. "Київ столиця України." (missing dash -> still identified as ZeroCopulaNominal!)
        AnalyzedDocument noDashDoc = BuildRealStructuredDocument("Київ столиця України.");
        IUkClauseTopologyLayer noDashLayer = RunStageAAndB(noDashDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(noDashDoc, "Київ").DocumentIndex] = [nounNom],
            [FindWord(noDashDoc, "столиця").DocumentIndex] = [nounFemNom],
            [FindWord(noDashDoc, "України").DocumentIndex] = [nounGen]
        });

        PredicateNucleus noDashNuc = noDashLayer.GetSentencePredicateNuclei(0).Should().ContainSingle().Subject;
        noDashNuc.Kind.Should().Be(PredicateNucleusKind.ZeroCopulaNominal);
        noDashNuc.SubjectTokenDocIndex.Should().Be(FindWord(noDashDoc, "Київ").DocumentIndex);
        noDashNuc.HeadTokenDocIndex.Should().Be(FindWord(noDashDoc, "столиця").DocumentIndex);

        // 4. Non-comma idiom verb suppression ("Роби що хочеш.") & comma-isolated ambiguous parenthetical ("Він, може, прийде.")
        AnalyzedDocument idiomDoc = BuildRealStructuredDocument("Роби що хочеш.");
        IUkClauseTopologyLayer idiomLayer = RunStageAAndB(idiomDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(idiomDoc, "Роби").DocumentIndex] = [verbImpr],
            [FindWord(idiomDoc, "що").DocumentIndex] = [conjTag],
            [FindWord(idiomDoc, "хочеш").DocumentIndex] = [verbPres2Sg]
        });

        idiomLayer.GetSentencePredicateNuclei(0).Should().ContainSingle()
            .Which.HeadTokenDocIndex.Should().Be(FindWord(idiomDoc, "Роби").DocumentIndex);

        AnalyzedDocument parenVerbDoc = BuildRealStructuredDocument("Він, може, прийде.");
        IUkClauseTopologyLayer parenVerbLayer = RunStageAAndB(parenVerbDoc, new Dictionary<int, UkMorphologyTag[]>
        {
            [FindWord(parenVerbDoc, "Він").DocumentIndex] = [new UkMorphologyTag(PartOfSpeech.Pronoun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular)],
            [FindWord(parenVerbDoc, "може").DocumentIndex] = [verbPres3Sg],
            [FindWord(parenVerbDoc, "прийде").DocumentIndex] = [verbFut3Sg]
        });

        parenVerbLayer.GetSentencePredicateNuclei(0).Should().ContainSingle()
            .Which.HeadTokenDocIndex.Should().Be(FindWord(parenVerbDoc, "прийде").DocumentIndex);
    }

    private AnalyzedDocument BuildRealStructuredDocument(string text)
    {
        var preTokenizer = new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault());
        var lexer = new UkrainianLexer();
        IReadOnlyList<TextFragment> fragments = preTokenizer.Scan(text);
        IReadOnlyList<Token> tokens = lexer.Tokenize(fragments);

        var breakOptions = new StructuralBreakOptions(_segProfile.Terminators, _segProfile.ClosingQuotes);
        ISentenceBoundaryRule[] rules =
        [
            new PunctuationBoundaryRule(),
            new DirectSpeechBoundaryRule(_segProfile),
            new ExclamationQuestionBoundaryRule(),
            new EllipsisBoundaryRule(),
            new AbbreviationBoundaryRule(_segProfile)
        ];

        var builder = new HierarchicalDocumentBuilder(breakOptions, rules);
        return builder.Build(new SourceText(text), text, SourceMap.Identity(text.Length), tokens, fragments);
    }

    private IUkClauseTopologyLayer RunStageAAndB(
        AnalyzedDocument doc,
        Dictionary<int, UkMorphologyTag[]> tagsByDocIndex,
        Dictionary<int, string>? lemmas = null)
    {
        int tokenCount = doc.Tokens.Count;
        var cands = new IReadOnlyList<MorphologicalEntry>[tokenCount];
        var packed = new PackedUkTag[tokenCount][];
        var known = new bool[tokenCount];
        var flags = new PunctuationTokenFlags[tokenCount];
        var mweBySentence = new IReadOnlyList<MweMatch>[doc.Sentences.Count];

        for (int i = 0; i < doc.Tokens.Count; i++)
        {
            Token tok = doc.Tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            int idx = tok.DocumentIndex;
            if (tagsByDocIndex.TryGetValue(idx, out UkMorphologyTag[]? customTags))
            {
                string lemma = lemmas is not null && lemmas.TryGetValue(idx, out string? customLemma)
                    ? customLemma
                    : UkrainianWordNormalizer.NormalizeForLexicon(tok.NormalizedText);

                cands[idx] = customTags.Select(t => new MorphologicalEntry(lemma, t)).ToArray();
                packed[idx] = customTags.Select(MorphBitmaskCodec.Pack).ToArray();
                known[idx] = true;
            }
            else
            {
                cands[idx] = [];
                packed[idx] = [];
                known[idx] = true;
            }
        }

        for (int s = 0; s < doc.Sentences.Count; s++)
            mweBySentence[s] = _tagger.TagSentence(doc.Sentences[s], cands, packed, known, flags);

        return _parser.ParseDocument(doc, flags, mweBySentence, cands, packed);
    }

    private static Token FindWord(AnalyzedDocument doc, string text) =>
        doc.Tokens.First(t => t.Kind == TokenKind.Word && string.Equals(t.Text, text, StringComparison.Ordinal));
}
