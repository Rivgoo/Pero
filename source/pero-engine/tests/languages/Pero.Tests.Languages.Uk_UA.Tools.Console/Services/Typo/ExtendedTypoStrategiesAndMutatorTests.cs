using Pero.Core.Identity;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Services.Typo;
using Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services.Typo;

public sealed class ExtendedTypoStrategiesAndMutatorTests
{
    [Fact]
    public void ExtendedStrategies_AllGenerateExpectedClassifiedMutations()
    {
        var rng = new Random(42);

        new ElongationStrategy().TryGenerateClassified("привіт", rng, out ClassifiedTypoResult elong).Should().BeTrue();
        elong.Domain.Should().Be("A");
        elong.Typo.Length.Should().BeGreaterThan("привіт".Length);

        new AnagramPermutationStrategy().TryGenerateClassified("систематизувати", rng, out ClassifiedTypoResult anagram).Should().BeTrue();
        anagram.Domain.Should().Be("B");
        anagram.Typo.Should().NotBe("систематизувати");
        anagram.Typo.Order().Should().Equal("систематизувати".Order());

        new HandShiftStrategy().TryGenerateClassified("книга", rng, out ClassifiedTypoResult shift).Should().BeTrue();
        shift.Domain.Should().Be("A");
        shift.Typo.Should().HaveLength(5);

        new FatFingerChordStrategy().TryGenerateClassified("систематизувати", rng, out ClassifiedTypoResult fat).Should().BeTrue();
        fat.Typo.Length.Should().BeGreaterThan("систематизувати".Length);

        new DittographyHaplographyStrategy().TryGenerateClassified("програмування", rng, out ClassifiedTypoResult dit).Should().BeTrue();
        dit.Typo.Length.Should().BeGreaterThan("програмування".Length);

        new CrossOsDiacriticStrategy().TryGenerateClassified("м'яч", rng, out ClassifiedTypoResult osSwap).Should().BeTrue();
        osSwap.Typo.Should().Be("мґяч");

        new RussianLayoutIntrusionStrategy().TryGenerateClassified("україна", rng, out ClassifiedTypoResult ru).Should().BeTrue();
        ru.Domain.Should().Be("F");

        new WrongLayoutEnToUkStrategy().TryGenerateClassified("привіт", rng, out ClassifiedTypoResult enLayout).Should().BeTrue();
        enLayout.Domain.Should().Be("F");

        new JcukenPunctuationSlipStrategy().TryGenerateClassified("м'яч", rng, out ClassifiedTypoResult apoLookalike).Should().BeTrue();
        apoLookalike.Typo.Should().Be("м`яч");

        new MobileDigitIntrusionStrategy().TryGenerateClassified("україна", rng, out ClassifiedTypoResult mobDigit).Should().BeTrue();
        mobDigit.Typo.Any(char.IsDigit).Should().BeTrue();

        new MojibakeStrategy().TryGenerateClassified("привіт", rng, out ClassifiedTypoResult moji).Should().BeTrue();
        moji.Domain.Should().Be("M");
        moji.Typo.Should().Contain("Р");
        new MojibakeStrategy().TryGenerateClassified("Ирій", rng, out _).Should().BeFalse("uppercase И produces undefined CP1251 0x98 control char");

        new LatynkaTransliterationStrategy().TryGenerateClassified("привіт", rng, out ClassifiedTypoResult latynka).Should().BeTrue();
        latynka.Typo.Should().Be("pryvit");

        new InvertedAndStickyCaseTypoStrategy().TryGenerateClassified("привіт", rng, out ClassifiedTypoResult inv).Should().BeTrue();
        char.IsLower(inv.Typo[0]).Should().BeTrue();
        char.IsUpper(inv.Typo[1]).Should().BeTrue();

        new ChainedCompoundTypoStrategy().TryGenerateClassified("привіт", rng, out ClassifiedTypoResult chained).Should().BeTrue();
        chained.Domain.Should().Be("H");

        new MobileEdgeNoiseStrategy().TryGenerateClassified("привіт", rng, out ClassifiedTypoResult edge).Should().BeTrue();
        edge.Typo.Length.Should().Be("привіт".Length + 1);
    }

    [Fact]
    public void SentenceTypoMutator_GeneratesValidMultiTokenAndFiniteVerbGatedRealWordCases()
    {
        var lexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa)
            .Add("я", "я", new UkMorphologyTag(PartOfSpeech.Pronoun), 30)
            .Add("не", "не", new UkMorphologyTag(PartOfSpeech.Particle), 30)
            .Add("знаю", "знати", new UkMorphologyTag(PartOfSpeech.Verb, tense: GrammarTense.Present, person: GrammarPerson.First), 28)
            .Add("по-українськи", "по-українськи", new UkMorphologyTag(PartOfSpeech.Adverb), 25);

        var mutator = new SentenceTypoMutator(lexicon);
        var rng = new Random(123);
        const string sentence = "Я не знаю по-українськи.";
        (int Start, int Length)[] spans = [(0, 1), (2, 2), (5, 4), (10, 13)];

        GeneratedTypoBenchmarkCase? html = mutator.TryMutateSentence(sentence, spans, 5, rng, "T-HTML");
        html.Should().NotBeNull();
        html!.ErrorClassId.Should().Be("TYP-M02");
        html.Input.Should().Contain("&nbsp;");

        GeneratedTypoBenchmarkCase? ellipsis = mutator.TryMutateSentence(sentence, spans, 6, rng, "T-ELL");
        ellipsis.Should().NotBeNull();
        ellipsis!.Input.Should().EndWith("....");

        GeneratedTypoBenchmarkCase? gibberish = mutator.TryMutateSentence(sentence, spans, 8, rng, "T-GIB");
        gibberish.Should().NotBeNull();
        gibberish!.ExpectAbstention.Should().BeTrue();

        GeneratedTypoBenchmarkCase? realWord = mutator.TryMutateSentence(sentence, spans, 9, rng, "T-RW");
        realWord.Should().NotBeNull();
        realWord!.ErrorClassId.Should().Be("TYP-I06");
        realWord.Input.Should().Contain("Я на знаю");

        GeneratedTypoBenchmarkCase? glued3 = mutator.TryMutateSentence(sentence, spans, 10, rng, "T-G3");
        glued3.Should().NotBeNull();
        glued3!.ErrorClassId.Should().Be("TYP-D04");
        glued3.TargetSpanText.Should().Be("Янезнаю");

        GeneratedTypoBenchmarkCase? missingHyphen = mutator.TryMutateSentence(sentence, spans, 12, rng, "T-HYP");
        missingHyphen.Should().NotBeNull();
        missingHyphen!.ErrorClassId.Should().Be("TYP-D13");
        missingHyphen.TargetSpanText.Should().Be("поукраїнськи");

        GeneratedNegativeImmunityCase stressedNeg = SentenceTypoMutator.CreateNegativeCase(sentence, 4, rng);
        stressedNeg.Input.Should().Contain("\u0301");
    }
}
