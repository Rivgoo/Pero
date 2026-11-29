using System.Diagnostics;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Engine.Data.Ngrams;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Languages.Uk_UA.Tools.Console.UI;

namespace Pero.Languages.Uk_UA.Tools.Console.Commands;

public sealed class AnalyzeNgramCommand
{
    private static readonly char[] _splitSeparators = [' ', '\t'];

    private readonly ConsoleInterface _ui;
    private readonly FileLocator _fileLocator;

    public AnalyzeNgramCommand(ConsoleInterface ui, FileLocator fileLocator)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(fileLocator);

        _ui = ui;
        _fileLocator = fileLocator;
    }

    public void Execute()
    {
        _ui.ShowHeader("Analyze N-gram Model (Format v2)");

        IReadOnlyList<string> files = _fileLocator.FindCompiledNgramModels();
        if (files.Count == 0)
        {
            _ui.ShowError("No .perongram files found in Compiled directory.");
            _ui.WaitForKey();
            return;
        }

        List<string> fileNames = [.. files.Select(static f => Path.GetFileName(f))];
        string selectedFile = files[_ui.SelectOption("Select a model to analyze", fileNames)];

        _ui.ShowMessage($"\nLoading model: {Path.GetFileName(selectedFile)}...");
        var sw = Stopwatch.StartNew();
        Result<NgramLanguageModel> loadResult;

        try
        {
            using var stream = new FileStream(selectedFile, FileMode.Open, FileAccess.Read, FileShare.Read);
            loadResult = NgramLanguageModel.Load(stream, LanguageCode.UkUa);
        }
        catch (IOException ex)
        {
            _ui.ShowError($"Failed to open N-gram model: {ex.Message}");
            _ui.WaitForKey();
            return;
        }

        sw.Stop();

        if (loadResult.IsFailure)
        {
            _ui.ShowError(loadResult.Error);
            _ui.WaitForKey();
            return;
        }

        NgramLanguageModel model = loadResult.Value;
        NgramModelMetadata meta = model.Metadata;

        _ui.ShowSuccess($"\nModel loaded in {sw.Elapsed.TotalMilliseconds:F2} ms.");
        _ui.ShowMessage("--- Statistics ---");
        _ui.ShowMessage($"Language:       {meta.Language}");
        _ui.ShowMessage($"Format Version: v{meta.FormatVersion}");
        _ui.ShowMessage($"Total Bigrams:  {meta.BigramCount:N0}");
        _ui.ShowMessage($"Total Trigrams: {meta.TrigramCount:N0}");
        _ui.ShowMessage($"Total Records:  {(long)meta.BigramCount + meta.TrigramCount:N0}");
        _ui.ShowMessage($"File Size:      {new FileInfo(selectedFile).Length / 1024.0 / 1024.0:F2} MB");
        _ui.ShowMessage("------------------");

        while (true)
        {
            _ui.ShowMessage("\nTest N-gram (Enter 2 or 3 words separated by space, or 'q' to quit):");
            string? input = _ui.PromptInput("> ");

            if (string.IsNullOrWhiteSpace(input))
                continue;

            if (input.Trim().Equals("q", StringComparison.OrdinalIgnoreCase))
                break;

            string[] words = input
                .ToLower(UkrainianLexer.UkCulture)
                .Replace('’', '\'')
                .Replace('ʼ', '\'')
                .Split(_splitSeparators, StringSplitOptions.RemoveEmptyEntries);

            if (words.Length == 2)
            {
                ulong h1 = MurmurHash3.Hash(words[0].AsSpan());
                ulong h2 = MurmurHash3.Hash(words[1].AsSpan());
                byte score = model.GetBigramScore(h1, h2);

                if (score > 0)
                    _ui.ShowSuccess($"Bigram ({words[0]}, {words[1]}) FOUND! Score: {score}/255");
                else
                    _ui.ShowError($"Bigram ({words[0]}, {words[1]}) not found.");
            }
            else if (words.Length == 3)
            {
                ulong h1 = MurmurHash3.Hash(words[0].AsSpan());
                ulong h2 = MurmurHash3.Hash(words[1].AsSpan());
                ulong h3 = MurmurHash3.Hash(words[2].AsSpan());

                byte biLeft = model.GetBigramScore(h1, h2);
                byte biRight = model.GetBigramScore(h2, h3);
                byte triScore = model.GetTrigramScore(h1, h2, h3);

                _ui.ShowMessage($"  Bigram 1 ({words[0]}, {words[1]}): {biLeft}/255");
                _ui.ShowMessage($"  Bigram 2 ({words[1]}, {words[2]}): {biRight}/255");

                if (triScore > 0)
                    _ui.ShowSuccess($"Trigram ({words[0]}, {words[1]}, {words[2]}) FOUND! Score: {triScore}/255");
                else
                    _ui.ShowError($"Trigram ({words[0]}, {words[1]}, {words[2]}) not found.");
            }
            else
            {
                _ui.ShowMessage("Please enter exactly 2 or 3 words.");
            }
        }
    }
}
