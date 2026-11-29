using Pero.Core.Pipeline;
using Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

namespace Pero.Tests.Languages.Uk_UA.Components.Spelling;

public sealed class SpellingHeuristicsTests
{
    [Fact]
    public void ApostropheHeuristic_InsertsApostropheAfterLabialsAndRBeforeIotatedVowels()
    {
        var heuristic = new ApostropheHeuristic();
        var results = new List<HeuristicCandidate>();

        heuristic.Generate("мяч".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("м'яч");

        results.Clear();
        heuristic.Generate("компютер".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("комп'ютер");

        results.Clear();
        heuristic.Generate("зїзд".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("з'їзд");

        results.Clear();
        heuristic.Generate("а".AsSpan(), results);
        results.Should().BeEmpty();
    }

    [Fact]
    public void ConsonantSimplificationHeuristic_GeneratesUkrainianSimplificationsAndGems()
    {
        var heuristic = new ConsonantSimplificationHeuristic();
        var results = new List<HeuristicCandidate>();

        heuristic.Generate("радістний".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("радісний");

        results.Clear();
        heuristic.Generate("виїздний".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("виїзний");

        results.Clear();
        heuristic.Generate("тиждний".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("тижний");

        results.Clear();
        heuristic.Generate("братчина".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("браччина");

        results.Clear();
        heuristic.Generate("здаєшся".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("здаєсся");

        results.Clear();
        heuristic.Generate(ReadOnlySpan<char>.Empty, results);
        results.Should().BeEmpty();
    }

    [Fact]
    public void PrefixHeuristic_EnforcesZPrefixAndRozBezVoicingRules()
    {
        var heuristic = new PrefixHeuristic();
        var results = new List<HeuristicCandidate>();

        heuristic.Generate("зфотографувати".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("сфотографувати");

        results.Clear();
        heuristic.Generate("сробити".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("зробити");

        results.Clear();
        heuristic.Generate("росписати".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("розписати");

        results.Clear();
        heuristic.Generate("беспека".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("безпека");

        results.Clear();
        heuristic.Generate("а".AsSpan(), results);
        results.Should().BeEmpty();
    }

    [Fact]
    public void RuleOfNineHeuristic_GeneratesSingleAndMultiOccurrenceFixesWithoutCorruptingValidSyllables()
    {
        var heuristic = new RuleOfNineHeuristic();
        var results = new List<HeuristicCandidate>();

        // EC-06 Regression Proof: "презідія" must yield "президія" without forcing "зі->зи" AND "ді->ди" simultaneously
        heuristic.Generate("презідія".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("президія");
        results.Should().NotContain(c => c.Word == "презідія");

        results.Clear();
        heuristic.Generate("дітіна".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("дитина");

        results.Clear();
        heuristic.Generate("директор".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("діректор");

        results.Clear();
        heuristic.Generate("а".AsSpan(), results);
        results.Should().BeEmpty();
    }

    [Fact]
    public void SurzhykSuffixAndVerbEndingHeuristics_GenerateExpectedCandidates()
    {
        var surzhyk = new SurzhykSuffixHeuristic();
        var verb = new VerbEndingHeuristic();
        var results = new List<HeuristicCandidate>();

        surzhyk.Generate("регуліровати".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("регулювати");

        results.Clear();
        surzhyk.Generate("будівельщик".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("будівельник");

        results.Clear();
        surzhyk.Generate("абв".AsSpan(), results);
        results.Should().BeEmpty();

        verb.Generate("робиця".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("робиться");

        results.Clear();
        verb.Generate("дивитця".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("дивиться");

        results.Clear();
        verb.Generate("дивися".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("дивишся");

        results.Clear();
        verb.Generate("ходит".AsSpan(), results);
        results.Select(static c => c.Word).Should().Contain("ходить");
    }
}
