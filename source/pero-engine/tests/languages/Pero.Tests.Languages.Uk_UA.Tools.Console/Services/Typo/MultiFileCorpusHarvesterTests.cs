using System.Text;
using Pero.Core.Identity;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Services.Typo;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services.Typo;

public sealed class MultiFileCorpusHarvesterTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "pero-harvester-tests", Guid.NewGuid().ToString("N"));

    public MultiFileCorpusHarvesterTests() => Directory.CreateDirectory(_tempRoot);

    [Fact]
    public void HarvestStratifiedAndHarvestLegacy_SampleAcrossManyDistinctFilesInsteadOfSingleFile()
    {
        FakeMorphologicalLexicon<UkMorphologyTag> lexicon = BuildVocabularyLexicon();
        List<string> corpusFiles = CreateMultiFileCorpus(fileCount: 12, sentencesPerFile: 25);

        var harvester = new MultiFileCorpusHarvester(lexicon);
        var progressEvents = new List<TestGenerationProgress>();
        var progress = new Progress<TestGenerationProgress>(p => progressEvents.Add(p));

        // 1. Legacy Harvester: 24 cases across 12 files (max 2 per file per pass) -> must touch >= 10 distinct files!
        LegacyHarvestSummary legacy = harvester.HarvestLegacy(
            corpusFiles,
            targetCases: 24,
            maxCasesPerFilePerPass: 1,
            seed: 2026,
            progress).AssertSuccess();

        legacy.Suite.Cases.Should().HaveCount(24);
        legacy.TotalCorpusFiles.Should().Be(12);
        legacy.DistinctContributingFiles.Should().BeGreaterThanOrEqualTo(
            10,
            "generator must sample round-robin across distinct corpus files instead of exhausting file #1");

        // 2. Stratified Harvester: 2 cases per bucket across 12 files -> must touch >= 10 distinct files!
        StratifiedHarvestSummary stratified = harvester.HarvestStratified(
            corpusFiles,
            casesPerBucket: 2,
            maxCasesPerFilePerPass: 2,
            seed: 2026,
            progress).AssertSuccess();

        stratified.BenchmarkSuite.Cases.Count.Should().BeGreaterThanOrEqualTo(30);
        stratified.NegativeSuite.Cases.Count.Should().BeGreaterThan(0);
        stratified.DistinctContributingFiles.Should().BeGreaterThanOrEqualTo(
            10,
            "stratified benchmark generator must distribute cases across all available corpus files");
        stratified.DomainCounts.Count.Should().BeGreaterThanOrEqualTo(6);
    }

    [Fact]
    public void Harvest_HandlesEmptyCorpusAndCancellationCleanly()
    {
        var harvester = new MultiFileCorpusHarvester(BuildVocabularyLexicon());

        harvester.HarvestLegacy([], 10, 2, 1).IsFailure.Should().BeTrue();
        harvester.HarvestStratified([], 2, 2, 1).IsFailure.Should().BeTrue();

        List<string> files = CreateMultiFileCorpus(fileCount: 2, sentencesPerFile: 10);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        harvester.HarvestLegacy(files, 50, 2, 1, cancellationToken: cts.Token).IsFailure.Should().BeTrue();
        harvester.HarvestStratified(files, 5, 2, 1, cancellationToken: cts.Token).IsFailure.Should().BeTrue();
    }

    private List<string> CreateMultiFileCorpus(int fileCount, int sentencesPerFile)
    {
        string[][] sentenceTemplates =
        [
            ["Сучасна", "українська", "мова", "швидко", "розвивається", "сьогодні"],
            ["Новий", "директор", "важливої", "школи", "читає", "книгу"],
            ["Велика", "країна", "будує", "світле", "майбутнє", "разом"],
            ["Молодий", "будівельник", "чесно", "виконує", "складну", "роботу"],
            ["Прекрасна", "природа", "дарує", "людям", "щиру", "радість"],
            ["Відомий", "письменник", "пише", "цікаву", "історію", "життя"],
            ["Розумна", "дитина", "охоче", "вивчає", "рідну", "літературу"],
            ["Щаслива", "родина", "відзначає", "велике", "народне", "свято"],
            ["Досвідчений", "вчитель", "пояснює", "складне", "правило", "мови"],
            ["Справжній", "друг", "завжди", "допомагає", "добрим", "словом"]
        ];

        string[] modifiers = ["завжди", "сьогодні", "впевнено", "рівно", "тихо", "повільно", "швидко", "давно", "часто", "глибоко", "щиро", "разом"];

        var paths = new List<string>(fileCount);
        for (int f = 0; f < fileCount; f++)
        {
            string path = Path.Combine(_tempRoot, $"corpus_{f:D2}.txt");
            var sb = new StringBuilder();
            string mod = modifiers[f % modifiers.Length];

            for (int s = 0; s < sentencesPerFile; s++)
            {
                string[] tpl = sentenceTemplates[(f + s) % sentenceTemplates.Length];
                sb.Append(tpl[0]).Append(' ')
                  .Append(tpl[1]).Append(' ')
                  .Append(mod).Append(' ')
                  .Append(tpl[2]).Append(' ')
                  .Append(tpl[3]).Append(' ')
                  .Append(tpl[4]).Append(' ')
                  .Append(tpl[5]).AppendLine(".");
            }

            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            paths.Add(path);
        }

        return paths;
    }

    private static FakeMorphologicalLexicon<UkMorphologyTag> BuildVocabularyLexicon()
    {
        var lex = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa);
        string[] words =
        [
            "сучасна", "українська", "мова", "швидко", "розвивається", "сьогодні",
            "новий", "директор", "важливої", "школи", "читає", "книгу",
            "велика", "країна", "будує", "світле", "майбутнє", "разом",
            "молодий", "будівельник", "чесно", "виконує", "складну", "роботу",
            "прекрасна", "природа", "дарує", "людям", "щиру", "радість",
            "відомий", "письменник", "пише", "цікаву", "історію", "життя",
            "розумна", "дитина", "охоче", "вивчає", "рідну", "літературу",
            "щаслива", "родина", "відзначає", "велике", "народне", "свято",
            "досвідчений", "вчитель", "пояснює", "складне", "правило", "мови",
            "справжній", "друг", "завжди", "допомагає", "добрим", "словом",
            "впевнено", "рівно", "тихо", "повільно", "давно", "часто", "глибоко", "щиро"
        ];

        foreach (string w in words)
            lex.Add(w, w, new UkMorphologyTag(PartOfSpeech.Noun), 25);

        return lex;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
