using System.Diagnostics;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Engine.Data.Fst;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Languages.Uk_UA.Tools.Console.UI;

namespace Pero.Languages.Uk_UA.Tools.Console.Commands;

public sealed class StressTestCommand
{
    private static readonly char[] _whitespaceSeparators = [' ', '\t'];

    private readonly ConsoleInterface _ui;
    private readonly FileLocator _fileLocator;

    public StressTestCommand(ConsoleInterface ui, FileLocator fileLocator)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(fileLocator);

        _ui = ui;
        _fileLocator = fileLocator;
    }

    public void Execute()
    {
        _ui.ShowHeader("Stress Test Dictionary Performance");

        IReadOnlyList<string> textFiles = _fileLocator.FindTextFiles();
        if (textFiles.Count == 0)
        {
            _ui.ShowError("No source .txt dictionaries found to prepare test data.");
            _ui.WaitForKey();
            return;
        }

        List<string> textNames = [.. textFiles.Select(static f => Path.GetFileName(f))];
        string textFile = textFiles[_ui.SelectOption("Select a source .txt to sample words from", textNames)];

        IReadOnlyList<string> dictFiles = _fileLocator.FindCompiledDictionaries();
        if (dictFiles.Count == 0)
        {
            _ui.ShowError("No compiled .perodic dictionaries found to test against.");
            _ui.WaitForKey();
            return;
        }

        List<string> dictNames = [.. dictFiles.Select(static f => Path.GetFileName(f))];
        string dictFile = dictFiles[_ui.SelectOption("Select a compiled .perodic dictionary to test", dictNames)];

        _ui.ShowMessage($"\nReading unique words from '{Path.GetFileName(textFile)}'...");
        List<string> allUniqueWords = ReadAllUniqueWords(textFile);
        if (allUniqueWords.Count == 0)
        {
            _ui.ShowError("Selected text file contains no words.");
            _ui.WaitForKey();
            return;
        }

        _ui.ShowMessage($"Found {allUniqueWords.Count:N0} unique words available for testing.");
        int wordsToTest = _ui.PromptForInteger("Enter the number of words to test", 1, allUniqueWords.Count);

        Shuffle(allUniqueWords);
        List<string> testWords = allUniqueWords.GetRange(0, wordsToTest);
        _ui.ShowMessage($"Selected {testWords.Count:N0} random words for the test.");

        _ui.ShowMessage("Loading binary dictionary into memory...");
        Result<FstMorphologicalLexicon<UkMorphologyTag>> loadResult;

        try
        {
            var decoder = new UkMorphologyDecoder();
            using var fileStream = new FileStream(dictFile, FileMode.Open, FileAccess.Read, FileShare.Read);
            loadResult = FstMorphologicalLexicon.Load(fileStream, decoder, LanguageCode.UkUa);
        }
        catch (IOException ex)
        {
            _ui.ShowError($"Failed to open dictionary: {ex.Message}");
            _ui.WaitForKey();
            return;
        }

        if (loadResult.IsFailure)
        {
            _ui.ShowError(loadResult.Error);
            _ui.WaitForKey();
            return;
        }

        FstMorphologicalLexicon<UkMorphologyTag> lexicon = loadResult.Value;
        _ui.ShowMessage("Measuring zero-alloc Contains() + full Analyze() throughput...");

        var swContains = Stopwatch.StartNew();
        int containsHits = 0;
        for (int i = 0; i < testWords.Count; i++)
        {
            if (lexicon.Contains(testWords[i].AsSpan()))
                containsHits++;
        }
        swContains.Stop();

        var swAnalyze = Stopwatch.StartNew();
        int totalEntries = 0;
        for (int i = 0; i < testWords.Count; i++)
            totalEntries += lexicon.Analyze(testWords[i]).Count;
        swAnalyze.Stop();

        PrintBenchmarks("Contains (Zero-Alloc FST)", wordsToTest, swContains.Elapsed, $"Hits: {containsHits:N0}");
        PrintBenchmarks("Analyze (Morph + Lemma)", wordsToTest, swAnalyze.Elapsed, $"Entries: {totalEntries:N0}");

        _ui.WaitForKey();
    }

    private void PrintBenchmarks(string mode, int count, TimeSpan elapsed, string extraMetric)
    {
        double totalMs = elapsed.TotalMilliseconds;
        double avgNs = (totalMs * 1_000_000d) / count;
        double opsPerSecond = elapsed.TotalSeconds > 0d ? count / elapsed.TotalSeconds : 0d;

        _ui.ShowSuccess($"\n--- {mode} ---");
        _ui.ShowMessage($"Total Lookups:    {count:N0} ({extraMetric})");
        _ui.ShowMessage($"Total Time:       {totalMs:F4} ms");
        _ui.ShowMessage($"Avg Time/Word:    {avgNs:F2} ns");
        _ui.ShowMessage($"Lookups/Second:   {opsPerSecond:N0} ops/sec");
    }

    private static List<string> ReadAllUniqueWords(string filePath)
    {
        var unique = new HashSet<string>(StringComparer.Ordinal);

        foreach (string line in File.ReadLines(filePath))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            string[] parts = line.Split(_whitespaceSeparators, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0)
                unique.Add(parts[0].ToLower(UkrainianLexer.UkCulture));
        }

        return [.. unique];
    }

    private static void Shuffle(List<string> list)
    {
        for (int n = list.Count - 1; n > 0; n--)
        {
            int k = Random.Shared.Next(n + 1);
            (list[k], list[n]) = (list[n], list[k]);
        }
    }
}
