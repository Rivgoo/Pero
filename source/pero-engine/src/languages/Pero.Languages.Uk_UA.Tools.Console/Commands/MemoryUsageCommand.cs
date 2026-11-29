using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Engine.Data.Fst;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Languages.Uk_UA.Tools.Console.UI;

namespace Pero.Languages.Uk_UA.Tools.Console.Commands;

public sealed class MemoryUsageCommand
{
    private readonly ConsoleInterface _ui;
    private readonly FileLocator _fileLocator;

    public MemoryUsageCommand(ConsoleInterface ui, FileLocator fileLocator)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(fileLocator);

        _ui = ui;
        _fileLocator = fileLocator;
    }

    public void Execute()
    {
        _ui.ShowHeader("Measure Dictionary Memory Usage");

        IReadOnlyList<string> dictFiles = _fileLocator.FindCompiledDictionaries();
        if (dictFiles.Count == 0)
        {
            _ui.ShowMessage("No compiled dictionaries (.perodic) found. Please compile a dictionary first.");
            _ui.WaitForKey();
            return;
        }

        List<string> fileNames = [.. dictFiles.Select(static f => Path.GetFileName(f))];
        string selectedFile = dictFiles[_ui.SelectOption("Select dictionary", fileNames)];

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long memoryBefore = GC.GetTotalMemory(forceFullCollection: true);
        Result<FstMorphologicalLexicon<UkMorphologyTag>> loadResult;

        try
        {
            var decoder = new UkMorphologyDecoder();
            using var fileStream = new FileStream(selectedFile, FileMode.Open, FileAccess.Read, FileShare.Read);
            loadResult = FstMorphologicalLexicon.Load(fileStream, decoder, LanguageCode.UkUa);
        }
        catch (IOException ex)
        {
            _ui.ShowError($"Failed to read dictionary: {ex.Message}");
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

        GC.Collect();
        GC.WaitForPendingFinalizers();
        long memoryAfter = GC.GetTotalMemory(forceFullCollection: true);
        long memoryUsed = Math.Max(0L, memoryAfter - memoryBefore);
        double bytesPerEntry = lexicon.Metadata.EntryCount > 0
            ? (double)memoryUsed / lexicon.Metadata.EntryCount
            : 0d;

        _ui.ShowSuccess("\nApproximate managed heap footprint of loaded lexicon:");
        _ui.ShowMessage($"Entries:         {lexicon.Metadata.EntryCount:N0} forms / {lexicon.Metadata.LemmaCount:N0} lemmas");
        _ui.ShowMessage($"Total Footprint: {memoryUsed:N0} bytes ({memoryUsed / 1024.0 / 1024.0:N2} MB)");
        _ui.ShowMessage($"Bytes / Form:    {bytesPerEntry:F2} B");

        _ui.WaitForKey();
        GC.KeepAlive(lexicon);
    }
}
