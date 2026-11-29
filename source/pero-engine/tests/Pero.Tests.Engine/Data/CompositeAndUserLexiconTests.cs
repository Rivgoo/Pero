using Pero.Core.Identity;
using Pero.Engine.Data.Lexicon;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Engine.Data;

public sealed class CompositeAndUserLexiconTests
{
    [Fact]
    public void IsKnownWord_FollowsLayeredPrecedenceAcrossSessionUserAndBaseLexicon()
    {
        var baseLexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa)
            .Add("слово", "слово", new SyntheticMorphologyTag("noun"), 20);

        var composite = new CompositeLexicon<SyntheticMorphologyTag>(baseLexicon);
        var userLexicon = new InMemoryUserLexicon();
        userLexicon.Add("Docker");
        var sessionIgnored = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "тимчасове" };

        composite.IsKnownWord("тимчасове".AsSpan(), userLexicon, sessionIgnored).Should().BeTrue();
        composite.IsKnownWord("docker".AsSpan(), userLexicon, sessionIgnored).Should().BeTrue();
        composite.IsKnownWord("слово".AsSpan(), userLexicon, sessionIgnored).Should().BeTrue();
        composite.IsKnownWord("невідоме".AsSpan(), userLexicon, sessionIgnored).Should().BeFalse();
        composite.IsKnownWord(ReadOnlySpan<char>.Empty, userLexicon, sessionIgnored).Should().BeFalse();
    }

    [Fact]
    public void Analyze_IsolatesPositiveAndNegativeCachesSoTyposNeverEvictValidWords()
    {
        var baseLexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa)
            .Add("книга", "книга", new SyntheticMorphologyTag("noun"), 20);

        var composite = new CompositeLexicon<SyntheticMorphologyTag>(baseLexicon, positiveCacheCapacity: 10, negativeCacheCapacity: 4);

        composite.Analyze("книга").Should().ContainSingle();

        for (int i = 0; i < 20; i++)
            composite.Analyze($"гібриш_{i}").Should().BeEmpty();

        composite.CreatePositiveCacheStatistics().TotalCount.Should().Be(1);
        composite.CreateNegativeCacheStatistics().TotalCount.Should().BeLessThanOrEqualTo(8);

        composite.Analyze("книга").Should().ContainSingle();
        composite.CreatePositiveCacheStatistics().Hits.Should().Be(1);

        composite.ClearCaches();
        composite.CreatePositiveCacheStatistics().TotalCount.Should().Be(0);
    }

    [Fact]
    public void InMemoryUserLexicon_SupportsAddRemoveReplaceAllAndClearSafely()
    {
        var lexicon = new InMemoryUserLexicon();
        lexicon.Add("  Петренко  ");
        lexicon.Add("Pero");

        lexicon.Words.Should().HaveCount(2);
        lexicon.Contains("петренко".AsSpan()).Should().BeTrue();
        lexicon.Remove("PERO").Should().BeTrue();
        lexicon.Remove("unknown").Should().BeFalse();

        lexicon.ReplaceAll([" один ", " ", "два"]);
        lexicon.Words.Should().BeEquivalentTo("один", "два");

        lexicon.Clear();
        lexicon.Words.Should().BeEmpty();
        lexicon.Contains(ReadOnlySpan<char>.Empty).Should().BeFalse();
    }
}
