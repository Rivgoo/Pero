using Pero.Core.Identity;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Penalty;
using Pero.Engine.Spelling.SymSpell;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Engine.Spelling;

public sealed class VirtualSymSpellEngineTests
{
    [Fact]
    public void GetCandidates_FindsOneEditDeletionsTranspositionsSubstitutionsAndInsertions()
    {
        var lexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa)
            .Add("слово", "слово", new SyntheticMorphologyTag("noun"), 25)
            .Add("книга", "книга", new SyntheticMorphologyTag("noun"), 28);

        SafePenaltyMatrix penalty = SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = ['а', 'в', 'г', 'и', 'к', 'л', 'н', 'о', 'с', 'е'],
            PhoneticPairs = [('е', 'и')],
            Vowels = new HashSet<char> { 'а', 'е', 'и', 'о' }
        }).AssertSuccess();

        var symSpell = new VirtualSymSpellEngine<SyntheticMorphologyTag>(lexicon, penalty);

        // Extra repeated char deletion ("слоово" -> "слово")
        IReadOnlyList<CorrectionCandidate<SyntheticMorphologyTag>> delRepeated = symSpell.GetCandidates("слоово");
        delRepeated.Should().ContainSingle().Which.Word.Should().Be("слово");
        delRepeated[0].EditDistance.Should().BeLessThan(0.5f);

        // Transposition ("слвоо" -> "слово")
        symSpell.GetCandidates("слвоо").Should().ContainSingle().Which.Word.Should().Be("слово");

        // Phonetic substitution ("кеига" -> wait "кнега" -> "книга")
        symSpell.GetCandidates("кнега").Should().ContainSingle().Which.Word.Should().Be("книга");

        // Missing char insertion ("слво" -> "слово")
        symSpell.GetCandidates("слво").Should().ContainSingle().Which.Word.Should().Be("слово");

        // Cutoff for word exceeding MaxWordLength
        symSpell.GetCandidates(new string('а', 25)).Should().BeEmpty();
    }

    [Fact]
    public void GetSplitCandidates_AppliesDistinctCostsForSingleCharVsMultiCharSplits()
    {
        var lexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa)
            .Add("у", "у", new SyntheticMorphologyTag("prep"), 30)
            .Add("лісі", "ліс", new SyntheticMorphologyTag("noun"), 20)
            .Add("привіт", "привіт", new SyntheticMorphologyTag("intj"), 25)
            .Add("світ", "світ", new SyntheticMorphologyTag("noun"), 24);

        SafePenaltyMatrix penalty = SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = ['у', 'л', 'і', 'с', 'п', 'р', 'в', 'т']
        }).AssertSuccess();

        var symSpell = new VirtualSymSpellEngine<SyntheticMorphologyTag>(lexicon, penalty);

        IReadOnlyList<CorrectionCandidate<SyntheticMorphologyTag>> singleCharSplit = symSpell.GetSplitCandidates("улісі");
        singleCharSplit.Should().ContainSingle();
        singleCharSplit[0].Word.Should().Be("у лісі");
        singleCharSplit[0].EditDistance.Should().Be(0.75f);
        singleCharSplit[0].Source.Should().Be("SymSpell.Split");

        IReadOnlyList<CorrectionCandidate<SyntheticMorphologyTag>> multiCharSplit = symSpell.GetSplitCandidates("привітсвіт");
        multiCharSplit.Should().ContainSingle();
        multiCharSplit[0].Word.Should().Be("привіт світ");
        multiCharSplit[0].EditDistance.Should().Be(0.40f);
    }
}
