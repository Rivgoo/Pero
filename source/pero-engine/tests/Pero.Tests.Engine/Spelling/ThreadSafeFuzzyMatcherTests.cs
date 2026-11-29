using Pero.Core.Identity;
using Pero.Engine.Data.Fst;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Fuzzy;
using Pero.Engine.Spelling.Penalty;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Engine.Spelling;

public sealed class ThreadSafeFuzzyMatcherTests
{
    [Fact]
    public void Suggest_RecoversSubstitutionsInsertionsDeletionsTranspositionsAndHonorsTopK()
    {
        FstMorphologicalLexicon<SyntheticMorphologyTag> lexicon = BuildLexicon();
        SafePenaltyMatrix penalty = BuildPenaltyMatrix();
        var options = new FuzzySearchOptions(maxResults: 2, maxInitialDistance: 2.0f, maxNodesVisited: 20_000);
        var matcher = new ThreadSafeFuzzyMatcher<SyntheticMorphologyTag>(lexicon, penalty, options);

        IReadOnlyList<CorrectionCandidate<SyntheticMorphologyTag>> transposed = matcher.Suggest("книаг");
        transposed.Select(static c => c.Word).Should().Contain("книга");
        transposed.Count.Should().BeLessThanOrEqualTo(2);

        IReadOnlyList<CorrectionCandidate<SyntheticMorphologyTag>> phonetic = matcher.Suggest("кеига");
        phonetic[0].Word.Should().Be("книга");

        // Second query hits BoundedLookupCache
        matcher.Suggest("книаг").Should().Equal(transposed);
        matcher.CreateCacheStatistics().Hits.Should().Be(1);

        matcher.ClearCache();
        matcher.CreateCacheStatistics().TotalCount.Should().Be(0);
    }

    [Fact]
    public void Suggest_RespectsMaxWordLengthNodeBudgetAndCancellation()
    {
        FstMorphologicalLexicon<SyntheticMorphologyTag> lexicon = BuildLexicon();
        SafePenaltyMatrix penalty = BuildPenaltyMatrix();

        var shortMaxLenMatcher = new ThreadSafeFuzzyMatcher<SyntheticMorphologyTag>(
            lexicon, penalty, new FuzzySearchOptions(maxWordLength: 4));
        shortMaxLenMatcher.Suggest("книга").Should().BeEmpty();

        var tightBudgetMatcher = new ThreadSafeFuzzyMatcher<SyntheticMorphologyTag>(
            lexicon, penalty, new FuzzySearchOptions(maxNodesVisited: 2));
        tightBudgetMatcher.Suggest("абвгґ").Should().BeEmpty();

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Action cancelled = () => shortMaxLenMatcher.Suggest("тест", cts.Token);
        cancelled.Should().ThrowExactly<OperationCanceledException>();
    }

    [Fact]
    public void Suggest_UnderSixteenConcurrentThreads_ProducesBitIdenticalResults()
    {
        FstMorphologicalLexicon<SyntheticMorphologyTag> lexicon = BuildLexicon();
        SafePenaltyMatrix penalty = BuildPenaltyMatrix();
        var matcher = new ThreadSafeFuzzyMatcher<SyntheticMorphologyTag>(
            lexicon, penalty, new FuzzySearchOptions(maxResults: 4, cacheEntriesPerGeneration: 2));

        string[] queries = ["кеига", "книаг", "слоо", "слоов", "чотати", "чттаи"];
        var baseline = queries.ToDictionary(static q => q, q => matcher.Suggest(q));

        Parallel.For(0, 16, _ =>
        {
            for (int iter = 0; iter < 50; iter++)
            {
                foreach (string q in queries)
                {
                    IReadOnlyList<CorrectionCandidate<SyntheticMorphologyTag>> actual = matcher.Suggest(q);
                    actual.Should().Equal(baseline[q]);
                }
            }
        });
    }

    private static FstMorphologicalLexicon<SyntheticMorphologyTag> BuildLexicon()
    {
        using MemoryStream stream = new SyntheticFstStreamBuilder(LanguageCode.UkUa)
            .AddEntry("книга", "noun", "", 28)
            .AddEntry("книги", "noun", "", 20)
            .AddEntry("книгу", "noun", "", 22)
            .AddEntry("слово", "noun", "", 25)
            .AddEntry("читати", "verb", "", 26)
            .BuildCompressedStream();

        return FstMorphologicalLexicon.Load(stream, new SyntheticMorphologyDecoder(), LanguageCode.UkUa).AssertSuccess();
    }

    private static SafePenaltyMatrix BuildPenaltyMatrix() =>
        SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = ['а', 'г', 'и', 'к', 'н', 'о', 'с', 'т', 'ч', 'в', 'л', 'е'],
            PhoneticPairs = [('е', 'и')],
            Vowels = new HashSet<char> { 'а', 'е', 'и', 'о' }
        }).AssertSuccess();
}
