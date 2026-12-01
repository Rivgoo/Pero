using System.Globalization;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Engine.Data.Fst;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Constants;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Serialization;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Languages.Uk_UA.Tools.Console.UI;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Languages.Uk_UA.Tools.Console.Commands;

public sealed class BuildNgramsCommand
{
    private readonly ConsoleInterface _ui;
    private readonly FileLocator _fileLocator;
    private readonly NgramBuilderFacade _builder;
    private readonly CacheManager _cacheManager;

    public BuildNgramsCommand(
        ConsoleInterface ui,
        FileLocator fileLocator,
        NgramBuilderFacade builder)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(fileLocator);
        ArgumentNullException.ThrowIfNull(builder);

        _ui = ui;
        _fileLocator = fileLocator;
        _builder = builder;
        _cacheManager = new CacheManager(fileLocator.BaseDirectory);
    }

    public void Execute()
    {
        _ui.ShowHeader("Build N-gram Language Model (Format v2 + Canonical Hasher)");

        IReadOnlyList<string> dictFiles = _fileLocator.FindCompiledDictionaries();
        if (dictFiles.Count == 0)
        {
            _ui.ShowError("No compiled morphological dictionaries (.perodic) found. Compile a dictionary first.");
            _ui.WaitForKey();
            return;
        }

        List<string> dictNames = [.. dictFiles.Select(static f => $"{Path.GetFileName(f)} ({ConsoleProgressRenderer.FormatBytes(new FileInfo(f).Length)})")];
        string selectedDictPath = dictFiles[_ui.SelectOption("Select a v2 dictionary for vocabulary filtering", dictNames)];

        string? autoCorpus = _fileLocator.TryResolveCorpusDirectory();
        if (autoCorpus is not null)
            _ui.ShowSuccess($"Auto-detected 'Corpus' directory in launch root: {autoCorpus}");

        string? suggestedCorpus = autoCorpus ?? TryGetCachedCorpusDirectory();
        string corpusDir = _ui.PromptWithDefault("Enter path to corpus directory", suggestedCorpus ?? string.Empty);

        IReadOnlyList<string> corpusFiles = _fileLocator.GetCorpusFiles(corpusDir);
        if (corpusFiles.Count == 0)
        {
            _ui.ShowError("No .txt corpus files found in the specified directory.");
            _ui.WaitForKey();
            return;
        }

        SystemMemoryProfile memProfile = SystemMemoryDetector.Detect();
        string defaultOutputPath = _fileLocator.GetNgramOutputPath(AppConstants.DefaultNgramFileName);
        string defaultTempDir = Path.Combine(_fileLocator.GetCacheDirectoryPath(), "ngrams");

        InteractiveNgramSettings settings = InteractiveNgramSettings.CreateDefault(
            selectedDictPath,
            Path.GetFullPath(corpusDir),
            defaultOutputPath,
            defaultTempDir,
            memProfile);

        if (!RunInteractiveConfiguration(settings, memProfile))
            return;

        ExecuteBuild(settings);
        _ui.WaitForKey();
        ForceGarbageCollection();
    }

    private bool RunInteractiveConfiguration(
        InteractiveNgramSettings settings,
        SystemMemoryProfile memProfile)
    {
        string? resourcesDir = _fileLocator.TryResolveUkrainianResourcesDirectory();

        while (true)
        {
            _ui.ShowHeader("Build N-gram Model (.perongram Format v2) — Settings");

            IReadOnlyList<string> corpusFiles = _fileLocator.GetCorpusFiles(settings.CorpusDirectory);
            CorpusFingerprint corpusFp = FileLocator.ComputeCorpusFingerprint(settings.CorpusDirectory, corpusFiles);
            int perThreadMb = Math.Max(1, (int)((settings.MemorySpillBudgetMb * 0.70d) / Math.Max(1, settings.MaxDegreeOfParallelism)));
            string deployTarget = resourcesDir is not null
                ? Path.Combine(resourcesDir, settings.ResolveDeployTargetFileName())
                : "<Repo Resources folder not found>";

            string quantParamLine = settings.QuantizationMode == NgramQuantizationMode.AdaptiveCorpusMax
                ? $"Min Adaptive MaxLog   : {settings.MinAdaptiveMaxLog:F2}  [Default: 10.00 | Floor for AdaptiveCorpusMax]"
                : $"Fixed Assumed MaxLog  : {settings.FixedAssumedMaxLog:F2}  [Default: 16.11]";

            _ui.ShowMessage($"  1. Vocabulary Lexicon      : {Path.GetFileName(settings.DictionaryPath)}");
            _ui.ShowMessage($"  2. Corpus Directory        : {settings.CorpusDirectory} ({corpusFp.FileCount:N0} files, {ConsoleProgressRenderer.FormatBytes(corpusFp.TotalBytes)})");
            _ui.ShowMessage($"  3. Output Path             : {settings.OutputPath}");
            _ui.ShowMessage($"  4. Min Bigram Frequency    : {settings.MinBigramFrequency}  [Default: 10]");
            _ui.ShowMessage($"  5. Min Trigram Frequency   : {settings.MinTrigramFrequency}  [Default: 7]");
            _ui.ShowMessage($"  6. Boundary Handling       : {settings.BoundaryMode}  [Default: StrictWordContiguous]");
            _ui.ShowMessage($"  7. Quantization Mode       : {settings.QuantizationMode}  [Default: AdaptiveCorpusMax]");
            _ui.ShowMessage($"  8. {quantParamLine}");
            _ui.ShowMessage($"  9. Normalize Apostrophes   : {settings.NormalizeApostrophes}  [Default: True]");
            _ui.ShowMessage($" 10. Parallel Threads        : {settings.MaxDegreeOfParallelism}  [Detected cores: {memProfile.ProcessorCount}]");
            _ui.ShowMessage($" 11. Memory Spill Budget     : {settings.MemorySpillBudgetMb:N0} MB  [Auto: 40% of {ConsoleProgressRenderer.FormatBytes(memProfile.TotalAvailableBytes)} | ~{perThreadMb:N0} MB/thread]");
            _ui.ShowMessage($" 12. Max Open Merge Streams  : {settings.MaxOpenMergeStreams}  [Default: 64 | Range: 4-512]");
            _ui.ShowMessage($" 13. Temp Cache Directory    : {settings.TempDirectory}");
            _ui.ShowMessage($" 14. Verify Binary After     : {settings.VerifyAfterBuild}  [Default: True | CRC-32 + sample probe]");
            _ui.ShowMessage($" 15. Deploy to Uk_UA Pack    : {settings.DeployToLanguagePack}  [Target: {deployTarget}]");
            _ui.ShowMessage(new string('-', 80));

            string? choice = _ui.PromptInput("[Enter] Start Build | [1-15] Edit Setting | [R] Reset Defaults | [C] Cancel");
            if (string.IsNullOrWhiteSpace(choice))
                return true;

            string trimmed = choice.Trim();
            if (trimmed.Equals("c", StringComparison.OrdinalIgnoreCase))
                return false;

            if (trimmed.Equals("r", StringComparison.OrdinalIgnoreCase))
            {
                settings = InteractiveNgramSettings.CreateDefault(
                    settings.DictionaryPath,
                    settings.CorpusDirectory,
                    _fileLocator.GetNgramOutputPath(AppConstants.DefaultNgramFileName),
                    Path.Combine(_fileLocator.GetCacheDirectoryPath(), "ngrams"),
                    memProfile);
                continue;
            }

            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int option))
                EditNgramSetting(settings, option, memProfile, resourcesDir);
        }
    }

    private void EditNgramSetting(
        InteractiveNgramSettings settings,
        int option,
        SystemMemoryProfile memProfile,
        string? resourcesDir)
    {
        switch (option)
        {
            case 1:
                IReadOnlyList<string> dicts = _fileLocator.FindCompiledDictionaries();
                if (dicts.Count > 0)
                {
                    List<string> names = [.. dicts.Select(static f => Path.GetFileName(f))];
                    settings.DictionaryPath = dicts[_ui.SelectOption("Select dictionary", names)];
                }
                break;

            case 2:
                string defaultDir = string.IsNullOrWhiteSpace(settings.CorpusDirectory)
                    ? (_fileLocator.TryResolveCorpusDirectory() ?? string.Empty)
                    : settings.CorpusDirectory;
                string nextDir = _ui.PromptWithDefault("Corpus directory", defaultDir);
                if (_fileLocator.GetCorpusFiles(nextDir).Count == 0)
                {
                    _ui.ShowError("Specified directory contains no .txt corpus files.");
                    _ui.WaitForKey();
                }
                else
                {
                    settings.CorpusDirectory = Path.GetFullPath(nextDir);
                }
                break;

            case 3:
                string fileName = _ui.PromptWithDefault("Output filename", Path.GetFileName(settings.OutputPath));
                settings.OutputPath = _fileLocator.GetNgramOutputPath(fileName);
                break;

            case 4:
                settings.MinBigramFrequency = _ui.PromptForInteger("Minimum bigram frequency", 1, 100_000, settings.MinBigramFrequency);
                break;

            case 5:
                settings.MinTrigramFrequency = _ui.PromptForInteger("Minimum trigram frequency", 1, 100_000, settings.MinTrigramFrequency);
                break;

            case 6:
                settings.BoundaryMode = _ui.PromptEnum("N-gram Boundary Mode", settings.BoundaryMode);
                break;

            case 7:
                settings.QuantizationMode = _ui.PromptEnum("N-gram Quantization Mode", settings.QuantizationMode);
                break;

            case 8:
                if (settings.QuantizationMode == NgramQuantizationMode.AdaptiveCorpusMax)
                    settings.MinAdaptiveMaxLog = _ui.PromptForDouble("Minimum adaptive max log floor", 1.0, 30.0, settings.MinAdaptiveMaxLog);
                else
                    settings.FixedAssumedMaxLog = _ui.PromptForDouble("Fixed assumed max log", 1.0, 30.0, settings.FixedAssumedMaxLog);
                break;

            case 9:
                settings.NormalizeApostrophes = _ui.PromptYesNo("Normalize typographic apostrophes (’/ʼ -> ')?", settings.NormalizeApostrophes);
                break;

            case 10:
                settings.MaxDegreeOfParallelism = _ui.PromptForInteger("Parallel worker threads", 1, Math.Max(1, memProfile.ProcessorCount * 2), settings.MaxDegreeOfParallelism);
                break;

            case 11:
                settings.MemorySpillBudgetMb = _ui.PromptForInteger("Memory spill budget (MB)", 256, 65_536, settings.MemorySpillBudgetMb);
                break;

            case 12:
                settings.MaxOpenMergeStreams = _ui.PromptForInteger("Max simultaneous open merge streams", 4, 512, settings.MaxOpenMergeStreams);
                break;

            case 13:
                string tempDir = _ui.PromptWithDefault("Temp cache directory", settings.TempDirectory);
                if (!string.IsNullOrWhiteSpace(tempDir))
                    settings.TempDirectory = Path.GetFullPath(tempDir);
                break;

            case 14:
                settings.VerifyAfterBuild = _ui.PromptYesNo("Verify generated binary with CRC-32 & sample probes?", settings.VerifyAfterBuild);
                break;

            case 15:
                if (resourcesDir is null)
                {
                    _ui.ShowWarning("Could not locate Pero.Languages.Uk_UA/Resources directory relative to workspace.");
                    _ui.WaitForKey();
                }
                else
                {
                    settings.DeployToLanguagePack = _ui.PromptYesNo("Copy compiled uk_UA.perongram to Pero.Languages.Uk_UA/Resources/?", settings.DeployToLanguagePack);
                }
                break;
        }
    }

    private void ExecuteBuild(InteractiveNgramSettings settings)
    {
        _ui.ShowHeader("Building N-gram Language Model...");
        _ui.ShowMessage($"Loading dictionary: {Path.GetFileName(settings.DictionaryPath)}...");

        Result<FstMorphologicalLexicon<UkMorphologyTag>> loadResult;
        try
        {
            var decoder = new UkMorphologyDecoder();
            using var stream = new FileStream(settings.DictionaryPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            loadResult = FstMorphologicalLexicon.Load(stream, decoder, LanguageCode.UkUa);
        }
        catch (IOException ex)
        {
            _ui.ShowError($"Failed to open dictionary: {ex.Message}");
            return;
        }

        if (loadResult.IsFailure)
        {
            _ui.ShowError(loadResult.Error);
            return;
        }

        FstMorphologicalLexicon<UkMorphologyTag> lexicon = loadResult.Value;
        _ui.ShowSuccess($"Vocabulary loaded ({lexicon.Metadata.EntryCount:N0} forms, {lexicon.Metadata.LemmaCount:N0} lemmas).");

        IReadOnlyList<string> corpusFiles = _fileLocator.GetCorpusFiles(settings.CorpusDirectory);
        NgramBuildOptions options = settings.ToNgramBuildOptions();
        var reporter = new ConsoleProgressReporter();

        Result<NgramBuildStatistics>? buildResult = null;
        _ui.ExecuteWithCancellation(ct =>
        {
            buildResult = _builder.Build(corpusFiles, lexicon, options, reporter, ct);
        });

        reporter.Complete();

        if (buildResult is null)
            return;

        if (buildResult.IsFailure)
        {
            if (buildResult.Error.ErrorType == ErrorType.Cancelled)
                DeleteQuietly(settings.OutputPath);

            _ui.ShowError(buildResult.Error);
            return;
        }

        NgramBuildStatistics stats = buildResult.Value;
        long sizeBytes = new FileInfo(stats.OutputPath).Length;

        _ui.ShowSuccess($"\nN-gram model built in {ConsoleProgressRenderer.FormatDuration(stats.Elapsed)} ({stats.Elapsed.TotalSeconds:F1} s).");
        _ui.ShowMessage("--- Format v2 N-gram Statistics ---");
        _ui.ShowMessage($"Output File:         {stats.OutputPath}");
        _ui.ShowMessage($"Language:            {stats.Language}");
        _ui.ShowMessage($"Files Processed:     {stats.ProcessedFilesCount:N0}");
        _ui.ShowMessage($"Valid Tokens:        {stats.ValidTokensProcessed:N0}");
        _ui.ShowMessage($"Bigrams Stored:      {stats.BigramCount:N0} (max raw count: {stats.ObservedMaxBigramCount:N0}, eff. maxLog: {stats.EffectiveBigramMaxLog:F2})");
        _ui.ShowMessage($"Trigrams Stored:     {stats.TrigramCount:N0} (max raw count: {stats.ObservedMaxTrigramCount:N0}, eff. maxLog: {stats.EffectiveTrigramMaxLog:F2})");
        _ui.ShowMessage($"Spilled Chunks:      {stats.SpilledChunksCount:N0}");
        _ui.ShowMessage($"Payload CRC-32:      0x{stats.PayloadCrc32:X8}");
        _ui.ShowMessage($"Output Size:         {ConsoleProgressRenderer.FormatBytes(sizeBytes)}");
        _ui.ShowMessage("-----------------------------------");

        if (settings.VerifyAfterBuild)
            RunVerification(stats.OutputPath);

        if (settings.DeployToLanguagePack)
            RunDeployment(stats.OutputPath, settings.ResolveDeployTargetFileName());
    }

    private void RunVerification(string outputPath)
    {
        Result<NgramVerificationReport> verifyResult =
            LanguageAssetDeployer.VerifyNgramModel(outputPath, LanguageCode.UkUa);

        if (verifyResult.IsFailure)
        {
            _ui.ShowError(verifyResult.Error);
            return;
        }

        NgramVerificationReport report = verifyResult.Value;
        _ui.ShowSuccess(
            $"Verification passed: loaded v{report.FormatVersion} in {report.LoadTimeMs:F1} ms " +
            $"({report.BigramCount:N0} bigrams, {report.TrigramCount:N0} trigrams, " +
            $"probe 'у цьому/році': bi={report.SampleBigramScore}/255, tri={report.SampleTrigramScore}/255).");
    }

    private void RunDeployment(string compiledPath, string targetFileName)
    {
        string? resourcesDir = _fileLocator.TryResolveUkrainianResourcesDirectory();
        if (resourcesDir is null)
        {
            _ui.ShowWarning("Skipping deployment: Pero.Languages.Uk_UA/Resources directory not found.");
            return;
        }

        string destination = Path.Combine(resourcesDir, targetFileName);
        Result<string> deployResult = LanguageAssetDeployer.DeployArtifact(compiledPath, destination);

        if (deployResult.IsFailure)
            _ui.ShowError(deployResult.Error);
        else
            _ui.ShowSuccess($"Deployed compiled N-gram model to: {deployResult.Value}");
    }

    private string? TryGetCachedCorpusDirectory()
    {
        if (!_cacheManager.Exists("frequencies"))
            return null;

        Result<FrequencyCachePayload> cacheResult = _cacheManager.Load(
            "frequencies",
            ConsoleJsonContext.Default.FrequencyCachePayload);

        if (cacheResult.IsSuccess && Directory.Exists(cacheResult.Value.CorpusDirectory))
            return cacheResult.Value.CorpusDirectory;

        return null;
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    private static void ForceGarbageCollection()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
