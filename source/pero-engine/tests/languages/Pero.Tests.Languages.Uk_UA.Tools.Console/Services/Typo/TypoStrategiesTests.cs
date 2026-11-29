using Pero.Languages.Uk_UA.Tools.Console.Services.Typo;
using Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services.Typo;

public sealed class TypoStrategiesTests
{
    [Fact]
    public void ApostropheStrategy_HandlesOmissionHypercorrectionAndNonApplicableWords()
    {
        var strategy = new ApostropheStrategy();
        var rng = new Random(42);

        strategy.TryGenerate("м'яч", rng, out string omitted, out string catOmit).Should().BeTrue();
        omitted.Should().Be("мяч");
        catOmit.Should().Be("Omission of Apostrophe");

        strategy.TryGenerate("свято", rng, out string inserted, out string catInsert).Should().BeTrue();
        inserted.Should().Be("св'ято");
        catInsert.Should().Be("Hypercorrection (False Apostrophe)");

        strategy.TryGenerate("книга", rng, out _, out _).Should().BeFalse();
        AssertNullGuards(strategy);
    }

    [Fact]
    public void ForeignWordStrategy_TogglesRuleOfNineVowels()
    {
        var strategy = new ForeignWordStrategy();
        var rng = new Random(42);

        strategy.TryGenerate("директор", rng, out string iTypo, out string cat1).Should().BeTrue();
        iTypo.Should().Be("діректор");
        cat1.Should().Be("Rule of Nine Violation (Foreign Words)");

        strategy.TryGenerate("зірка", rng, out string yTypo, out _).Should().BeTrue();
        yTypo.Should().Be("зирка");

        strategy.TryGenerate("око", rng, out _, out _).Should().BeFalse();
        AssertNullGuards(strategy);
    }

    [Fact]
    public void GeminationStrategy_HandlesLossAndHypercorrection()
    {
        var strategy = new GeminationStrategy();
        var rng = new Random(42);

        strategy.TryGenerate("життя", rng, out string lost, out string catLoss).Should().BeTrue();
        lost.Should().Be("житя");
        catLoss.Should().Be("Loss of Gemination");

        strategy.TryGenerate("літо", new SequenceRandom(0), out string doubled, out string catHyper).Should().BeTrue();
        doubled.Should().Be("лліто");
        catHyper.Should().Be("Hypercorrection (False Gemination)");

        strategy.TryGenerate("дім", rng, out _, out _).Should().BeFalse();
        AssertNullGuards(strategy);
    }

    [Fact]
    public void HomoglyphStrategy_ReplacesCyrillicLookalikeWithLatinAndSkipsUnmappedWords()
    {
        var strategy = new HomoglyphStrategy();
        var rng = new Random(42);

        strategy.TryGenerate("книга", new SequenceRandom(0), out string homo, out string category).Should().BeTrue();
        homo.Should().Be("книгa");
        category.Should().Be("Homoglyph (Cyrillic-Latin mix)");

        strategy.TryGenerate("щит", rng, out _, out _).Should().BeFalse();
        AssertNullGuards(strategy);
    }

    [Fact]
    public void KeyboardTypoStrategy_CoversAllFourMutationOperationsAndEdgeRejections()
    {
        var strategy = new KeyboardTypoStrategy();

        // Op 0: Transposition ("книга", swap index 0 & 1 -> "нкига")
        strategy.TryGenerate("книга", new SequenceRandom(0, 0), out string transp, out string catTransp).Should().BeTrue();
        transp.Should().Be("нкига");
        catTransp.Should().Be("Transposition");

        // Op 1: Omission ("книга", remove index 2 -> "кнга")
        strategy.TryGenerate("книга", new SequenceRandom(1, 2), out string omit, out string catOmit).Should().BeTrue();
        omit.Should().Be("кнга");
        catOmit.Should().Be("Omission");

        // Op 2: Double Strike ("книга", duplicate index 1 -> "кннига")
        strategy.TryGenerate("книга", new SequenceRandom(2, 1), out string dbl, out string catDbl).Should().BeTrue();
        dbl.Should().Be("кннига");
        catDbl.Should().Be("Double Strike");

        // Op 3: Neighbor Substitution ("книга", index 0 -> 'к' neighbors ['у','е','п','а'], pick 0 -> 'у')
        strategy.TryGenerate("книга", new SequenceRandom(3, 0, 0), out string neigh, out string catNeigh).Should().BeTrue();
        neigh.Should().Be("унига");
        catNeigh.Should().Be("Keyboard Neighbor Substitution");

        // Op 3 on char absent from _neighbors ('ґ') returns false cleanly
        strategy.TryGenerate("ґґ", new SequenceRandom(3, 0), out _, out _).Should().BeFalse();

        // Single-char word returns false
        strategy.TryGenerate("я", new Random(1), out _, out _).Should().BeFalse();
        AssertNullGuards(strategy);
    }

    [Fact]
    public void PhoneticConsonantAndVowelStrategies_MutateMatchingPositionsOnly()
    {
        var consonant = new PhoneticConsonantStrategy();
        var vowel = new PhoneticVowelStrategy();

        consonant.TryGenerate("дім", new SequenceRandom(0), out string consTypo, out string consCat).Should().BeTrue();
        consTypo.Should().Be("тім");
        consCat.Should().Be("Phonetic Consonant Assimilation/Dissimilation");
        consonant.TryGenerate("кіно", new Random(1), out _, out _).Should().BeFalse();

        // Vowel strategy intentionally skips index 0: "еж" has 'е' only at index 0 -> false!
        vowel.TryGenerate("еж", new Random(1), out _, out _).Should().BeFalse();
        vowel.TryGenerate("книга", new SequenceRandom(0), out string vowelTypo, out string vowelCat).Should().BeTrue();
        vowelTypo.Should().BeOneOf("кнега", "кніга");
        vowelCat.Should().Be("Phonetic Vowel Substitution");

        AssertNullGuards(consonant);
        AssertNullGuards(vowel);
    }

    [Fact]
    public void PrefixSimplificationSoftSignAndSurzhykStrategies_CoverAllRuleBranches()
    {
        var rng = new Random(42);

        // PrefixStrategy (6 branches + miss)
        var prefix = new PrefixStrategy();
        prefix.TryGenerate("сказати", rng, out string p1, out _).Should().BeTrue();
        p1.Should().Be("зказати");
        prefix.TryGenerate("зробити", rng, out string p2, out _).Should().BeTrue();
        p2.Should().Be("сробити");
        prefix.TryGenerate("прекрасно", rng, out string p3, out _).Should().BeTrue();
        p3.Should().Be("прикрасно");
        prefix.TryGenerate("прийти", rng, out string p4, out _).Should().BeTrue();
        p4.Should().Be("прейти");
        prefix.TryGenerate("розмова", rng, out string p5, out _).Should().BeTrue();
        p5.Should().Be("росмова");
        prefix.TryGenerate("безпека", rng, out string p6, out _).Should().BeTrue();
        p6.Should().Be("беспека");
        prefix.TryGenerate("книга", rng, out _, out _).Should().BeFalse();

        // SimplificationStrategy
        var simpl = new SimplificationStrategy();
        simpl.TryGenerate("радісний", rng, out string s1, out _).Should().BeTrue();
        s1.Should().Be("радістний");
        simpl.TryGenerate("тижневий", rng, out string s2, out _).Should().BeTrue();
        s2.Should().Be("тиждневий");
        simpl.TryGenerate("книга", rng, out _, out _).Should().BeFalse();

        // SoftSignStrategy
        var soft = new SoftSignStrategy();
        soft.TryGenerate("сіль", rng, out string omitSoft, out string softCat1).Should().BeTrue();
        omitSoft.Should().Be("сіл");
        softCat1.Should().Be("Omission of Soft Sign");

        soft.TryGenerate("бути", new SequenceRandom(0), out string addSoft, out string softCat2).Should().BeTrue();
        addSoft.Should().Be("бутьи");
        softCat2.Should().Be("Hypercorrection (False Soft Sign)");

        soft.TryGenerate("мама", rng, out _, out _).Should().BeFalse();

        // SurzhykSuffixStrategy
        var surzhyk = new SurzhykSuffixStrategy();
        surzhyk.TryGenerate("будівельник", rng, out string z1, out string zCat).Should().BeTrue();
        z1.Should().Be("будівельщик");
        zCat.Should().Be("Morphological Surzhyk Suffix");
        surzhyk.TryGenerate("книга", rng, out _, out _).Should().BeFalse();

        AssertNullGuards(prefix);
        AssertNullGuards(simpl);
        AssertNullGuards(soft);
        AssertNullGuards(surzhyk);
    }

    private static void AssertNullGuards(ITypoStrategy strategy)
    {
        ((Action)(() => strategy.TryGenerate(null!, new Random(1), out _, out _)))
            .Should().ThrowExactly<ArgumentNullException>();
        ((Action)(() => strategy.TryGenerate("слово", null!, out _, out _)))
            .Should().ThrowExactly<ArgumentNullException>();
    }

    private sealed class SequenceRandom(params int[] values) : Random
    {
        private int _index;

        public override int Next(int maxValue)
        {
            int raw = _index < values.Length ? values[_index++] : 0;
            return Math.Abs(raw) % maxValue;
        }

        public override int Next(int minValue, int maxValue)
        {
            int raw = _index < values.Length ? values[_index++] : minValue;
            return Math.Clamp(raw, minValue, maxValue - 1);
        }
    }
}
