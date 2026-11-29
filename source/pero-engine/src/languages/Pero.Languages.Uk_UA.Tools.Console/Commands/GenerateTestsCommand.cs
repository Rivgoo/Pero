using System.Diagnostics;
using System.Text.Json;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Engine.Data.Fst;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Serialization;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Languages.Uk_UA.Tools.Console.Services.Typo;
using Pero.Languages.Uk_UA.Tools.Console.UI;

namespace Pero.Languages.Uk_UA.Tools.Console.Commands;

public sealed class GenerateTestsCommand
{
    private const int StreamReadBufferBytes = 64 * 1024;
    private static readonly char[] _sentenceSeparators = ['.', '!', '?'];

    private readonly ConsoleInterface _ui;
    private readonly FileLocator _fileLocator;

    public GenerateTestsCommand(ConsoleInterface ui, FileLocator fileLocator)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(fileLocator);

        _ui = ui;
        _fileLocator = fileLocator;
    }

    public void Execute()
    {
        _ui.ShowHeader("Generate Full-Sentence Spell-Check Tests");

        IReadOnlyList<string> dictFiles = _fileLocator.FindCompiledDictionaries();
        if (dictFiles.Count == 0)
        {
            _ui.ShowError("Compile the morphological dictionary first (.perodic).");
            _ui.WaitForKey();
            return;
        }

        List<string> dictNames = [.. dictFiles.Select(static f => Path.GetFileName(f))];
        string selectedDictPath = dictFiles[_ui.SelectOption("Select Dictionary", dictNames)];

        Result<FstMorphologicalLexicon<UkMorphologyTag>> loadResult;
        try
        {
            var decoder = new UkMorphologyDecoder();
            using var stream = new FileStream(selectedDictPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            loadResult = FstMorphologicalLexicon.Load(stream, decoder, LanguageCode.UkUa);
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

        string? corpusDir = _ui.PromptInput("Enter path to corpus directory");
        IReadOnlyList<string> corpusFiles = _fileLocator.GetCorpusFiles(corpusDir ?? string.Empty);
        if (corpusFiles.Count == 0)
        {
            _ui.ShowError("No .txt corpus files found in the specified directory.");
            _ui.WaitForKey();
            return;
        }

        int targetTests = _ui.PromptForInteger("How many test cases to generate?", 100, 50_000, defaultValue: 1_000);

        _ui.ShowMessage("\nHarvesting clean sentences and generating realistic typos...");

        var typoGenerator = new TypoGenerator(lexicon);
        var testSuite = new SpellingTestSuite();
        var uniqueInputs = new HashSet<string>(StringComparer.Ordinal);
        List<string> shuffledFiles = [.. corpusFiles];
        Shuffle(shuffledFiles);

        var sw = Stopwatch.StartNew();

        foreach (string file in shuffledFiles)
        {
            if (testSuite.Cases.Count >= targetTests)
                break;

            HarvestFromFile(file, targetTests, lexicon, typoGenerator, uniqueInputs, testSuite);
        }

        sw.Stop();

        string outPath = _fileLocator.GetGeneratedTestsOutputPath();
        string json = JsonSerializer.Serialize(testSuite, ConsoleJsonContext.RelaxedOptions);
        File.WriteAllText(outPath, json);

        _ui.ShowSuccess($"\n\nSuccessfully generated {testSuite.Cases.Count:N0} tests in {sw.Elapsed.TotalSeconds:F1} s.");
        _ui.ShowMessage($"Saved to: {outPath}");
        _ui.WaitForKey();
    }

    private static void HarvestFromFile(
        string file,
        int targetTests,
        FstMorphologicalLexicon<UkMorphologyTag> lexicon,
        TypoGenerator typoGenerator,
        HashSet<string> uniqueInputs,
        SpellingTestSuite testSuite)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, StreamReadBufferBytes);
        using var reader = new StreamReader(fs);

        var wordSpans = new List<WordTokenSpan>(16);
        var eligibleIndices = new List<int>(16);
        string? line;

        while ((line = reader.ReadLine()) is not null && testSuite.Cases.Count < targetTests)
        {
            string[] phrases = line.Split(_sentenceSeparators, StringSplitOptions.RemoveEmptyEntries);

            foreach (string rawPhrase in phrases)
            {
                if (testSuite.Cases.Count >= targetTests)
                    break;

                if (string.IsNullOrWhiteSpace(rawPhrase))
                    continue;

                string phrase = rawPhrase.Trim();
                ExtractWordSpans(phrase, wordSpans);

                if (wordSpans.Count is < 3 or > 15)
                    continue;

                if (!AreAllWordsValid(phrase, wordSpans, lexicon))
                    continue;

                eligibleIndices.Clear();
                for (int i = 0; i < wordSpans.Count; i++)
                {
                    if (wordSpans[i].Length >= 4)
                        eligibleIndices.Add(i);
                }

                if (eligibleIndices.Count == 0)
                    continue;

                int chosenIdx = eligibleIndices[Random.Shared.Next(eligibleIndices.Count)];
                WordTokenSpan targetSpan = wordSpans[chosenIdx];
                string originalWord = phrase.Substring(targetSpan.Start, targetSpan.Length);
                string normalizedTarget = NormalizeForLookup(originalWord);

                (string Typo, string Type)? generated = typoGenerator.Generate(normalizedTarget);
                if (generated is null)
                    continue;

                string formattedTypo = MatchCapitalization(generated.Value.Typo, originalWord);

                // Replace strictly the chosen token occurrence (avoiding regex \b breakage on apostrophes)
                string inputContext = string.Concat(
                    phrase.AsSpan(0, targetSpan.Start),
                    formattedTypo,
                    phrase.AsSpan(targetSpan.Start + targetSpan.Length));

                if (!uniqueInputs.Add(inputContext))
                    continue;

                testSuite.Cases.Add(new SpellingTestCase
                {
                    Name = $"{generated.Value.Type} | {normalizedTarget}",
                    Input = inputContext,
                    Expected = originalWord
                });

                if (testSuite.Cases.Count % 100 == 0)
                    System.Console.Write($"\rGenerated {testSuite.Cases.Count:N0} / {targetTests:N0}...");
            }
        }
    }

    private static void ExtractWordSpans(string phrase, List<WordTokenSpan> destination)
    {
        destination.Clear();
        int i = 0;

        while (i < phrase.Length)
        {
            while (i < phrase.Length && !IsWordBodyChar(phrase[i]))
                i++;

            if (i >= phrase.Length)
                break;

            int start = i;
            while (i < phrase.Length && IsWordBodyChar(phrase[i]))
                i++;

            int end = i - 1;
            while (start <= end && IsJoiner(phrase[start]))
                start++;
            while (end >= start && IsJoiner(phrase[end]))
                end--;

            if (end >= start)
                destination.Add(new WordTokenSpan(start, end - start + 1));
        }
    }

    private static bool AreAllWordsValid(
        string phrase,
        List<WordTokenSpan> wordSpans,
        FstMorphologicalLexicon<UkMorphologyTag> lexicon)
    {
        for (int i = 0; i < wordSpans.Count; i++)
        {
            WordTokenSpan span = wordSpans[i];
            ReadOnlySpan<char> slice = phrase.AsSpan(span.Start, span.Length);

            foreach (char c in slice)
            {
                if (char.IsDigit(c))
                    return false;
            }

            string normalized = NormalizeForLookup(slice.ToString());
            if (!lexicon.Contains(normalized.AsSpan()))
                return false;
        }

        return true;
    }

    private static string NormalizeForLookup(string word) =>
        word.ToLower(UkrainianLexer.UkCulture)
            .Replace('’', '\'')
            .Replace('ʼ', '\'');

    private static string MatchCapitalization(string suggestion, string original)
    {
        if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(suggestion))
            return suggestion;

        bool hasLetters = false;
        bool allUpper = true;

        foreach (char c in original)
        {
            if (!char.IsLetter(c))
                continue;

            hasLetters = true;
            if (!char.IsUpper(c))
            {
                allUpper = false;
                break;
            }
        }

        if (hasLetters && allUpper)
            return suggestion.ToUpper(UkrainianLexer.UkCulture);

        if (char.IsUpper(original[0]))
            return char.ToUpper(suggestion[0], UkrainianLexer.UkCulture) + suggestion[1..];

        return suggestion;
    }

    private static bool IsWordBodyChar(char c) =>
        char.IsLetterOrDigit(c) || IsJoiner(c);

    private static bool IsJoiner(char c) =>
        c is '\'' or '’' or 'ʼ' or '-';

    private static void Shuffle(List<string> list)
    {
        for (int n = list.Count - 1; n > 0; n--)
        {
            int k = Random.Shared.Next(n + 1);
            (list[k], list[n]) = (list[n], list[k]);
        }
    }

    private readonly record struct WordTokenSpan(int Start, int Length);
}
