using System.Diagnostics;
using System.Text;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Core.Morphology;
using Pero.Engine.Data.Fst;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Languages.Uk_UA.Tools.Console.UI;

namespace Pero.Languages.Uk_UA.Tools.Console.Commands;

public sealed class AnalyzeCommand
{
    private readonly ConsoleInterface _ui;
    private readonly FileLocator _fileLocator;

    public AnalyzeCommand(ConsoleInterface ui, FileLocator fileLocator)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(fileLocator);

        _ui = ui;
        _fileLocator = fileLocator;
    }

    public void Execute()
    {
        _ui.ShowHeader("Analyze Word & Morphology");

        IReadOnlyList<string> dictFiles = _fileLocator.FindCompiledDictionaries();
        if (dictFiles.Count == 0)
        {
            _ui.ShowMessage("No compiled dictionaries (.perodic) found. Please compile a dictionary first.");
            _ui.WaitForKey();
            return;
        }

        List<string> fileNames = [.. dictFiles.Select(static f => Path.GetFileName(f))];
        string selectedFile = dictFiles[_ui.SelectOption("Select a dictionary", fileNames)];

        int analysisMode = _ui.SelectOption("Select Report Mode",
        [
            "Standard (Lookup only)",
            "Full (Lookup + Generate Paradigm)"
        ]);
        bool showParadigm = analysisMode == 1;

        _ui.ShowMessage($"\nLoading dictionary: {Path.GetFileName(selectedFile)}...");
        var stopwatch = Stopwatch.StartNew();
        Result<FstMorphologicalLexicon<UkMorphologyTag>> loadResult;

        try
        {
            var decoder = new UkMorphologyDecoder();
            using var fileStream = new FileStream(selectedFile, FileMode.Open, FileAccess.Read, FileShare.Read);
            loadResult = FstMorphologicalLexicon.Load(fileStream, decoder, LanguageCode.UkUa);
        }
        catch (IOException ex)
        {
            _ui.ShowError($"Failed to open dictionary: {ex.Message}");
            _ui.WaitForKey();
            return;
        }

        stopwatch.Stop();

        if (loadResult.IsFailure)
        {
            _ui.ShowError(loadResult.Error);
            _ui.WaitForKey();
            return;
        }

        FstMorphologicalLexicon<UkMorphologyTag> lexicon = loadResult.Value;
        _ui.ShowSuccess(
            $"Dictionary loaded in {stopwatch.ElapsedMilliseconds:N0} ms " +
            $"(v{lexicon.Metadata.FormatVersion}, {lexicon.Metadata.EntryCount:N0} forms, {lexicon.Metadata.LemmaCount:N0} lemmas).");

        while (true)
        {
            _ui.ShowMessage("\n" + new string('-', 30));
            string? input = _ui.PromptInput("Enter a word to analyze (or 'q' to quit)");

            if (string.IsNullOrWhiteSpace(input))
                continue;

            string trimmed = input.Trim();
            if (trimmed.Equals("q", StringComparison.OrdinalIgnoreCase))
                break;

            string word = NormalizeWord(trimmed);

            stopwatch.Restart();
            IReadOnlyList<MorphologicalEntry> results = lexicon.Analyze(word);
            stopwatch.Stop();

            if (results.Count == 0)
            {
                _ui.ShowError($"Word '{word}' not found in {stopwatch.Elapsed.TotalMilliseconds:F4} ms.");
                continue;
            }

            _ui.ShowSuccess($"Found {results.Count} variant(s) in {stopwatch.Elapsed.TotalMilliseconds:F4} ms:");

            foreach (MorphologicalEntry info in results)
            {
                _ui.ShowMessage("\n>>> Result:");
                _ui.ShowMessage($"  Lemma:    {info.Lemma.ToUpper(UkrainianLexer.UkCulture)}");
                _ui.ShowMessage($"  Tags:     {FormatTags(info.Tag)}");
            }

            if (showParadigm)
            {
                foreach (string lemma in results.Select(static r => r.Lemma).Distinct(StringComparer.Ordinal))
                    GenerateAndShowParadigm(lexicon, lemma);
            }
        }
    }

    private void GenerateAndShowParadigm(FstMorphologicalLexicon<UkMorphologyTag> lexicon, string lemma)
    {
        System.Console.WriteLine();
        _ui.ShowMessage($"=== PARADIGM FOR: {lemma.ToUpper(UkrainianLexer.UkCulture)} ===");

        var stopwatch = Stopwatch.StartNew();
        IReadOnlyList<WordForm<UkMorphologyTag>> allForms = lexicon.GetAllForms(lemma)
            .OrderBy(static f => f.Tag.PartOfSpeech)
            .ThenBy(static f => f.Tag.Case)
            .ThenBy(static f => f.Tag.Number)
            .ThenBy(static f => f.Tag.Gender)
            .ThenBy(static f => f.Tag.Person)
            .ToArray();
        stopwatch.Stop();

        if (allForms.Count == 0)
        {
            _ui.ShowError("Paradigm data not found (Lemma FST missing or empty).");
            return;
        }

        _ui.ShowMessage($"{"WORD FORM",-22} | {"MORPHOLOGICAL TAGS"}");
        _ui.ShowMessage(new string('-', 64));

        foreach (WordForm<UkMorphologyTag> form in allForms)
            _ui.ShowMessage($"{form.Form,-22} | {FormatTags(form.Tag)}");

        _ui.ShowMessage(new string('-', 64));
        _ui.ShowMessage($"Total forms: {allForms.Count} | Generation time: {stopwatch.Elapsed.TotalMilliseconds:F4} ms");
    }

    private static string NormalizeWord(string input) =>
        input
            .ToLower(UkrainianLexer.UkCulture)
            .Replace('’', '\'')
            .Replace('ʼ', '\'');

    private static string FormatTags(MorphologicalTag abstractTag)
    {
        if (abstractTag is not UkMorphologyTag t)
            return "Unknown Tag";

        var sb = new StringBuilder();
        sb.Append($"POS:{t.PartOfSpeech} ");

        if (t.Case != GrammarCase.None)
            sb.Append($"Case:{t.Case} ");
        if (t.Gender != GrammarGender.None)
            sb.Append($"Gen:{t.Gender} ");
        if (t.Number != GrammarNumber.None)
            sb.Append($"Num:{t.Number} ");
        if (t.Animacy != GrammarAnimacy.None)
            sb.Append($"Anim:{t.Animacy} ");
        if (t.Aspect != GrammarAspect.None)
            sb.Append($"Asp:{t.Aspect} ");
        if (t.Person != GrammarPerson.None)
            sb.Append($"Pers:{t.Person} ");
        if (t.Tense != GrammarTense.None)
            sb.Append($"Tense:{t.Tense} ");
        if (t.Features != GrammarFeatures.None)
            sb.Append($"[{t.Features}]");

        return sb.ToString().Trim();
    }
}
