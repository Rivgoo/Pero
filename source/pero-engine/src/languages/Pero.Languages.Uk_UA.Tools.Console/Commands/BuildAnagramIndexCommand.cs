using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Engine.Data.Fst;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Constants;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Languages.Uk_UA.Tools.Console.UI;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Languages.Uk_UA.Tools.Console.Commands;

/// <summary>
/// Builds, verifies, and optionally deploys a Format v1 <c>.peroanagram</c> sorted-signature index
/// directly from any compiled <c>.perodic</c> FST dictionary.
/// </summary>
public sealed class BuildAnagramIndexCommand
{
    private readonly ConsoleInterface _ui;
    private readonly FileLocator _fileLocator;
    private readonly AnagramIndexCompiler _compiler;

    public BuildAnagramIndexCommand(
        ConsoleInterface ui,
        FileLocator fileLocator,
        AnagramIndexCompiler compiler)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(fileLocator);
        ArgumentNullException.ThrowIfNull(compiler);

        _ui = ui;
        _fileLocator = fileLocator;
        _compiler = compiler;
    }

    public void Execute()
    {
        _ui.ShowHeader("Build Anagram Signature Index (Format v1 .peroanagram)");

        IReadOnlyList<string> dictFiles = _fileLocator.FindCompiledDictionaries();
        if (dictFiles.Count == 0)
        {
            string? resourcesDir = _fileLocator.TryResolveUkrainianResourcesDirectory();
            string? embeddedDict = resourcesDir is not null
                ? Path.Combine(resourcesDir, AppConstants.DefaultDictionaryFileName)
                : null;

            if (embeddedDict is not null && File.Exists(embeddedDict))
            {
                dictFiles = [embeddedDict];
            }
            else
            {
                _ui.ShowError("No compiled .perodic dictionary found. Compile a dictionary first.");
                _ui.WaitForKey();
                return;
            }
        }

        List<string> names = [.. dictFiles.Select(static f => $"{Path.GetFileName(f)} ({ConsoleProgressRenderer.FormatBytes(new FileInfo(f).Length)})")];
        string selectedDict = dictFiles[_ui.SelectOption("Select source .perodic dictionary", names)];
        int maxEntries = _ui.PromptForInteger("Maximum indexed forms (sorted by corpus frequency)", 10_000, 1_000_000, defaultValue: 180_000);
        string outputPath = _fileLocator.GetAnagramOutputPath(AppConstants.DefaultAnagramFileName);
        bool deploy = _ui.PromptYesNo("Deploy uk_UA.peroanagram into Pero.Languages.Uk_UA/Resources/?", defaultValue: true);

        Result<AnagramBuildStatistics> buildResult = CompileFromPerodic(selectedDict, outputPath, maxEntries, _compiler);
        if (buildResult.IsFailure)
        {
            _ui.ShowError(buildResult.Error);
            _ui.WaitForKey();
            return;
        }

        AnagramBuildStatistics stats = buildResult.Value;
        long sizeBytes = new FileInfo(outputPath).Length;

        _ui.ShowSuccess($"Anagram index built in {stats.Elapsed.TotalSeconds:F2} s.");
        _ui.ShowMessage($"Output File:        {outputPath}");
        _ui.ShowMessage($"Indexed Forms:      {stats.EntryCount:N0} ({stats.UniqueSignatureCount:N0} unique signatures)");
        _ui.ShowMessage($"String Pool Size:   {ConsoleProgressRenderer.FormatBytes(stats.StringPoolBytes)}");
        _ui.ShowMessage($"Compressed Size:    {ConsoleProgressRenderer.FormatBytes(sizeBytes)}");
        _ui.ShowMessage($"Payload CRC-32:     0x{stats.PayloadCrc32:X8}");

        Result<AnagramVerificationReport> verify = LanguageAssetDeployer.VerifyAnagramIndex(outputPath, LanguageCode.UkUa);
        if (verify.IsFailure)
        {
            _ui.ShowError(verify.Error);
        }
        else
        {
            _ui.ShowSuccess(
                $"Verification passed: loaded v{verify.Value.FormatVersion} in {verify.Value.LoadTimeMs:F1} ms " +
                $"({verify.Value.EntryCount:N0} entries, probes: [{string.Join(", ", verify.Value.SampleHits)}]).");
        }

        if (deploy)
        {
            string? resourcesDir = _fileLocator.TryResolveUkrainianResourcesDirectory();
            if (resourcesDir is null)
            {
                _ui.ShowWarning("Could not locate Pero.Languages.Uk_UA/Resources directory for deployment.");
            }
            else
            {
                string dest = Path.Combine(resourcesDir, AppConstants.DefaultAnagramFileName);
                Result<string> deployResult = LanguageAssetDeployer.DeployArtifact(outputPath, dest);
                if (deployResult.IsFailure)
                    _ui.ShowError(deployResult.Error);
                else
                    _ui.ShowSuccess($"Deployed anagram index to: {deployResult.Value}");
            }
        }

        _ui.WaitForKey();
    }

    public static int ExecuteBatch(string dictionaryPath, string outputPath, int maxEntries = 180_000)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dictionaryPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        var compiler = new AnagramIndexCompiler();
        Result<AnagramBuildStatistics> result = CompileFromPerodic(dictionaryPath, outputPath, maxEntries, compiler);
        if (result.IsFailure)
        {
            System.Console.Error.WriteLine($"[ERROR] [{result.Error.Code}] {result.Error.Description}");
            return 1;
        }

        AnagramBuildStatistics stats = result.Value;
        long compressedSize = new FileInfo(outputPath).Length;
        System.Console.WriteLine(
            $"[OK] Built '{outputPath}' ({stats.EntryCount:N0} entries, {stats.UniqueSignatureCount:N0} signatures, " +
            $"{ConsoleProgressRenderer.FormatBytes(compressedSize)} deflated, CRC32=0x{stats.PayloadCrc32:X8}) in {stats.Elapsed.TotalSeconds:F2} s.");

        Result<AnagramVerificationReport> verify = LanguageAssetDeployer.VerifyAnagramIndex(outputPath, LanguageCode.UkUa);
        if (verify.IsFailure)
        {
            System.Console.Error.WriteLine($"[ERROR] Verification failed: [{verify.Error.Code}] {verify.Error.Description}");
            return 1;
        }

        System.Console.WriteLine(
            $"[OK] Verified v{verify.Value.FormatVersion} in {verify.Value.LoadTimeMs:F1} ms " +
            $"(probes: [{string.Join(", ", verify.Value.SampleHits)}]).");
        return 0;
    }

    internal static Result<AnagramBuildStatistics> CompileFromPerodic(
        string dictionaryPath,
        string outputPath,
        int maxEntries,
        AnagramIndexCompiler compiler,
        CancellationToken cancellationToken = default)
    {
        Result<FstMorphologicalLexicon<UkMorphologyTag>> loadResult;
        try
        {
            var decoder = new UkMorphologyDecoder();
            using var dictStream = new FileStream(dictionaryPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            loadResult = FstMorphologicalLexicon.Load(dictStream, decoder, LanguageCode.UkUa);
        }
        catch (IOException ex)
        {
            return Pero.Tools.Compiler.Errors.CompilerErrors.IoFailure(dictionaryPath, ex.Message);
        }

        if (loadResult.IsFailure)
            return loadResult.ToFailure<AnagramBuildStatistics>();

        string? outDir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrEmpty(outDir))
            Directory.CreateDirectory(outDir);

        var options = new AnagramBuildOptions(
            LanguageCode.UkUa,
            maxEntries: maxEntries,
            normalizationCulture: UkrainianLexer.UkCulture);

        try
        {
            using var outStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
            return compiler.Compile(loadResult.Value.EnumerateSurfaceForms(cancellationToken), outStream, options, cancellationToken);
        }
        catch (IOException ex)
        {
            return Pero.Tools.Compiler.Errors.CompilerErrors.IoFailure(outputPath, ex.Message);
        }
    }
}
