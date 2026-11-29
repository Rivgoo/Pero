using Pero.Core.Identity;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Services.Typo;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services.Typo;

public sealed class TypoGeneratorTests
{
    [Fact]
    public void Generate_ValidatesNullLexiconAndRejectsShortOrWhitespaceInputs()
    {
        ((Action)(() => _ = new TypoGenerator(null!))).Should().ThrowExactly<ArgumentNullException>();

        var lexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa);
        var generator = new TypoGenerator(lexicon, new Random(10));

        generator.Generate(string.Empty).Should().BeNull();
        generator.Generate("   ").Should().BeNull();
        generator.Generate("кіт").Should().BeNull("words shorter than 4 chars are skipped");
    }

    [Fact]
    public void Generate_ProducesRealisticOovTypo_AndRejectsCandidatesAlreadyInLexicon()
    {
        var lexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa)
            .Add("прекрасно", "прекрасно", new UkMorphologyTag(PartOfSpeech.Adverb), 20);

        var generator = new TypoGenerator(lexicon, new Random(77));
        (string Typo, string Type)? generated = generator.Generate("прекрасно");

        generated.Should().NotBeNull();
        generated!.Value.Typo.Should().NotBe("прекрасно");
        generated.Value.Type.Should().NotBeNullOrWhiteSpace();
        lexicon.Contains(generated.Value.Typo.AsSpan()).Should().BeFalse();

        // If every generated variant of a word is already present in lexicon, returns null cleanly
        var saturatedLexicon = new AlwaysContainsLexicon();
        var blockedGenerator = new TypoGenerator(saturatedLexicon, new Random(1));
        blockedGenerator.Generate("прекрасно").Should().BeNull();
    }

    private sealed class AlwaysContainsLexicon : Pero.Core.Lexicon.IMorphologicalLexicon<UkMorphologyTag>
    {
        public Pero.Core.Lexicon.LexiconMetadata Metadata { get; } = new(LanguageCode.UkUa, 1, 1, 2);
        public bool Contains(ReadOnlySpan<char> word) => !word.IsEmpty;
        public bool TryGetFrequencyAndTags(ReadOnlySpan<char> word, out byte frequency, out UkMorphologyTag[] tags)
        {
            frequency = 1;
            tags = [];
            return false;
        }
        public IReadOnlyList<Pero.Core.Morphology.MorphologicalEntry> Analyze(string word) => [];
        public IReadOnlyList<Pero.Core.Morphology.WordForm<UkMorphologyTag>> GetAllForms(string lemma) => [];
    }
}
