using System.Globalization;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Serialization;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Languages.Uk_UA.Tools.Console.UI;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Languages.Uk_UA.Tools.Console.Commands;

public sealed class CompileCommand
{
    private const string FrequenciesCacheKey = "frequencies";

    private readonly ConsoleInterface _ui;
    private readonly FileLocator _fileLocator;
    private readonly FstSuffixDictionaryCompilerFacade _compiler;
    private readonly CacheManager _cacheManager;

    public CompileCommand(
        ConsoleInterface ui,
        FileLocator fileLocator,
        FstSuffixDictionaryCompilerFacade compiler)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(fileLocator);
        ArgumentNullException.ThrowIfNull(compiler);

        _ui = ui;
        _fileLocator = fileLocator;
        _compiler = compiler;
        _cacheManager = new CacheManager(fileLocator.BaseDirectory);
    }

    public void Execute()
    {
        _ui.ShowHeader("Compile FST Dictionary (Format v2 + CRC-32)");

        IReadOnlyList<string> textFiles = _fileLocator.FindTextFiles();
        if (textFiles.Count == 0)
        {
            _ui.ShowError($"No .txt files found in '{_fileLocator.BaseDirectory}'.");
            _ui.WaitForKey();
            return;
        }

        List<string> fileNames = [.. textFiles.Select(static f => $"{Path.GetFileName(f)} ({ConsoleProgressRenderer.FormatBytes(new FileInfo(f).Length)})")];
        int selection = _ui.SelectOption("Select a source dictionary file to compile", fileNames);
        string selectedFile = textFiles[selection];

        FrequencyCachePayload? existingCache = TryPeekCache();
        string? autoCorpusDir = _fileLocator.TryResolveCorpusDirectory();
        string? lastCorpusDir = existingCache is not null && Directory.Exists(existingCache.CorpusDirectory)
            ? existingCache.CorpusDirectory
            : null;
        string? initialCorpusDir = autoCorpusDir ?? lastCorpusDir;

        InteractiveCompileSettings settings = InteractiveCompileSettings.CreateDefault(
            selectedFile,
            _fileLocator.GetOutputPath(selectedFile),
            initialCorpusDir);

        if (!RunInteractiveConfiguration(settings, existingCache, autoCorpusDir))
            return;

        ExecuteCompilation(settings, existingCache);
        _ui.WaitForKey();
        ForceGarbageCollection();
    }

    private bool RunInteractiveConfiguration(
        InteractiveCompileSettings settings,
        FrequencyCachePayload? existingCache,
        string? autoDetectedCorpusDir)
    {
        string? resourcesDir = _fileLocator.TryResolveUkrainianResourcesDirectory();

        while (true)
        {
            _ui.ShowHeader("Compile Morphological Dictionary (.perodic Format v2) — Settings");

            long sourceSize = new FileInfo(settings.SourceFilePath).Length;
            IReadOnlyList<string> corpusFiles = _fileLocator.GetCorpusFiles(settings.CorpusDirectory);
            CorpusFingerprint? corpusFp = corpusFiles.Count > 0
                ? FileLocator.ComputeCorpusFingerprint(settings.CorpusDirectory, corpusFiles)
                : null;

            bool isAutoDetected = autoDetectedCorpusDir is not null &&
                                  string.Equals(settings.CorpusDirectory, autoDetectedCorpusDir, StringComparison.OrdinalIgnoreCase);

            string corpusTag = isAutoDetected ? " [Auto-detected 'Corpus']" : string.Empty;
            string corpusDisplay = corpusFp.HasValue
                ? $"{settings.CorpusDirectory} ({corpusFp.Value.FileCount:N0} files, {ConsoleProgressRenderer.FormatBytes(corpusFp.Value.TotalBytes)}){corpusTag}"
                : (string.IsNullOrWhiteSpace(settings.CorpusDirectory)
                    ? "<None> (unweighted frequencies)"
                    : $"{settings.CorpusDirectory} [0 .txt files found]{corpusTag}");

            string cacheStatus = DescribeCacheStatus(settings, existingCache, corpusFp);
            string deployTarget = resourcesDir is not null
                ? Path.Combine(resourcesDir, settings.ResolveDeployTargetFileName())
                : "<Repo Resources folder not found>";

            _ui.ShowMessage($"  1. Source Dictionary       : {Path.GetFileName(settings.SourceFilePath)} ({ConsoleProgressRenderer.FormatBytes(sourceSize)})");
            _ui.ShowMessage($"  2. Output Path             : {settings.OutputPath}");
            _ui.ShowMessage($"  3. Corpus Directory        : {corpusDisplay}");
            _ui.ShowMessage($"  4. Frequency Cache Policy  : {settings.CachePolicy} ({cacheStatus})");
            _ui.ShowMessage($"  5. Filter Corpus by Dict   : {settings.FilterCorpusByDictionary}  [Default: True | Eliminates OOV RAM bloat]");
            _ui.ShowMessage($"  6. Lowercase Entries       : {settings.LowercaseEntries}  [Default: True | Required for uk-UA runtime]");
            _ui.ShowMessage($"  7. Normalize Apostrophes   : {settings.NormalizeApostrophes}  [Default: True | Unifies ' / ’ / ʼ]");
            _ui.ShowMessage($"  8. Skip Malformed Lines    : {settings.SkipMalformedLines}  [Default: True]");
            _ui.ShowMessage($"  9. Parallel Threads        : {settings.MaxDegreeOfParallelism}  [Detected CPU cores: {Environment.ProcessorCount}]");
            _ui.ShowMessage($" 10. Verify Binary After     : {settings.VerifyAfterBuild}  [Default: True | CRC-32 + sample probe]");
            _ui.ShowMessage($" 11. Deploy to Uk_UA Pack    : {settings.DeployToLanguagePack}  [Target: {deployTarget}]");
            _ui.ShowMessage(new string('-', 80));

            string? choice = _ui.PromptInput("[Enter] Start Compilation | [1-11] Edit Setting | [R] Reset Defaults | [C] Cancel");
            if (string.IsNullOrWhiteSpace(choice))
                return true;

            string trimmed = choice.Trim();
            if (trimmed.Equals("c", StringComparison.OrdinalIgnoreCase))
                return false;

            if (trimmed.Equals("r", StringComparison.OrdinalIgnoreCase))
            {
                string currentSource = settings.SourceFilePath;
                settings = InteractiveCompileSettings.CreateDefault(
                    currentSource,
                    _fileLocator.GetOutputPath(currentSource),
                    autoDetectedCorpusDir ?? existingCache?.CorpusDirectory);
                continue;
            }

            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int option))
                EditCompileSetting(settings, option, resourcesDir);
        }
    }

    private void EditCompileSetting(InteractiveCompileSettings settings, int option, string? resourcesDir)
    {
        switch (option)
        {
            case 1:
                IReadOnlyList<string> files = _fileLocator.FindTextFiles();
                if (files.Count > 0)
                {
                    List<string> labels = [.. files.Select(static f => $"{Path.GetFileName(f)} ({ConsoleProgressRenderer.FormatBytes(new FileInfo(f).Length)})")];
                    int idx = _ui.SelectOption("Select source dictionary", labels);
                    settings.SourceFilePath = files[idx];
                }
                break;

            case 2:
                string fileName = _ui.PromptWithDefault("Output filename", Path.GetFileName(settings.OutputPath));
                settings.OutputPath = _fileLocator.GetOutputPath(fileName);
                break;

            case 3:
                string defaultDir = string.IsNullOrWhiteSpace(settings.CorpusDirectory)
                    ? (_fileLocator.TryResolveCorpusDirectory() ?? string.Empty)
                    : settings.CorpusDirectory;
                string dir = _ui.PromptWithDefault("Corpus directory (leave blank to clear)", defaultDir);
                settings.CorpusDirectory = string.IsNullOrWhiteSpace(dir) ? string.Empty : Path.GetFullPath(dir);
                break;

            case 4:
                settings.CachePolicy = _ui.PromptEnum("Frequency Cache Policy", settings.CachePolicy);
                break;

            case 5:
                settings.FilterCorpusByDictionary = _ui.PromptYesNo("Filter corpus tokens against dictionary forms?", settings.FilterCorpusByDictionary);
                break;

            case 6:
                settings.LowercaseEntries = _ui.PromptYesNo("Lowercase entries during compilation?", settings.LowercaseEntries);
                break;

            case 7:
                settings.NormalizeApostrophes = _ui.PromptYesNo("Normalize typographic apostrophes (’/ʼ -> ')?", settings.NormalizeApostrophes);
                break;

            case 8:
                settings.SkipMalformedLines = _ui.PromptYesNo("Skip malformed input lines?", settings.SkipMalformedLines);
                break;

            case 9:
                settings.MaxDegreeOfParallelism = _ui.PromptForInteger("Parallel worker threads", 1, Math.Max(1, Environment.ProcessorCount * 2), settings.MaxDegreeOfParallelism);
                break;

            case 10:
                settings.VerifyAfterBuild = _ui.PromptYesNo("Verify generated binary with CRC-32 & sample probes?", settings.VerifyAfterBuild);
                break;

            case 11:
                if (resourcesDir is null)
                {
                    _ui.ShowWarning("Could not locate Pero.Languages.Uk_UA/Resources directory relative to workspace.");
                    _ui.WaitForKey();
                }
                else
                {
                    settings.DeployToLanguagePack = _ui.PromptYesNo("Copy compiled uk_UA.perodic to Pero.Languages.Uk_UA/Resources/?", settings.DeployToLanguagePack);
                }
                break;
        }
    }

    private void ExecuteCompilation(InteractiveCompileSettings settings, FrequencyCachePayload? existingCache)
    {
        _ui.ShowHeader("Compiling Morphological Dictionary...");

        Result<FstBuildStatistics>? finalCompileResult = null;
        IReadOnlyDictionary<string, byte>? frequencies = null;
        bool willAnalyzeCorpus = ShouldComputeOrLoadFrequencies(settings, existingCache);
        var reporter = new ConsoleProgressReporter(
            ConsoleProgressReporter.CreateFstPhaseWeights(willAnalyzeCorpus),
            hasCorpusFrequencyStep: willAnalyzeCorpus);

        _ui.ExecuteWithCancellation(ct =>
        {
            if (willAnalyzeCorpus)
            {
                Result<IReadOnlyDictionary<string, byte>?> freqResult = ResolveQuantizedFrequencies(
                    settings,
                    existingCache,
                    reporter,
                    ct);

                if (freqResult.IsFailure)
                {
                    finalCompileResult = freqResult.ToFailure<FstBuildStatistics>();
                    return;
                }

                frequencies = freqResult.Value;
            }

            FstBuildOptions options = settings.ToFstBuildOptions();

            try
            {
                using var inputStream = new FileStream(
                    settings.SourceFilePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 1024 * 1024,
                    FileOptions.SequentialScan);

                using var outputStream = new FileStream(
                    settings.OutputPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None);

                finalCompileResult = _compiler.Compile(
                    inputStream,
                    outputStream,
                    options,
                    frequencies,
                    reporter,
                    ct);
            }
            catch (IOException ex)
            {
                finalCompileResult = Error.ResourceUnavailable("Compile.FileIo", ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                finalCompileResult = Error.ResourceUnavailable("Compile.AccessDenied", ex.Message);
            }
        });

        reporter.Complete();

        if (finalCompileResult is null)
            return;

        if (finalCompileResult.IsFailure)
        {
            if (finalCompileResult.Error.ErrorType == ErrorType.Cancelled)
                DeleteQuietly(settings.OutputPath);

            _ui.ShowError(finalCompileResult.Error);
            return;
        }

        FstBuildStatistics stats = finalCompileResult.Value;
        long compressedBytes = new FileInfo(settings.OutputPath).Length;

        _ui.ShowSuccess($"\nCompilation finished in {ConsoleProgressRenderer.FormatDuration(stats.Elapsed)} ({stats.Elapsed.TotalSeconds:F1} s).");
        _ui.ShowMessage("--- Format v2 Dictionary Statistics ---");
        _ui.ShowMessage($"Output File:      {settings.OutputPath}");
        _ui.ShowMessage($"Language:         {stats.Language}");
        _ui.ShowMessage($"Surface Forms:    {stats.EntryCount:N0}");
        _ui.ShowMessage($"Unique Lemmas:    {stats.LemmaCount:N0}");
        _ui.ShowMessage($"Forward Nodes:    {stats.ForwardNodesCount:N0} ({ConsoleProgressRenderer.FormatBytes(stats.ForwardFstBytes)})");
        _ui.ShowMessage($"Lemma Nodes:      {stats.LemmaNodesCount:N0} ({ConsoleProgressRenderer.FormatBytes(stats.LemmaFstBytes)})");
        _ui.ShowMessage($"Forward Rules:    {stats.ForwardRulesCount:N0}");
        _ui.ShowMessage($"Reverse Rules:    {stats.ReverseRulesCount:N0}");
        _ui.ShowMessage($"Paradigms:        {stats.ParadigmsCount:N0}");
        _ui.ShowMessage($"Tagsets:          {stats.TagsetsCount:N0}");
        _ui.ShowMessage($"Skipped Lines:    {stats.SkippedLinesCount:N0}");
        _ui.ShowMessage($"Payload CRC-32:   0x{stats.PayloadCrc32:X8}");
        _ui.ShowMessage($"Compressed Size:  {ConsoleProgressRenderer.FormatBytes(compressedBytes)}");
        _ui.ShowMessage("---------------------------------------");

        if (settings.VerifyAfterBuild)
            RunVerification(settings.OutputPath);

        if (settings.DeployToLanguagePack)
            RunDeployment(settings.OutputPath, settings.ResolveDeployTargetFileName());
    }

    private Result<IReadOnlyDictionary<string, byte>?> ResolveQuantizedFrequencies(
        InteractiveCompileSettings settings,
        FrequencyCachePayload? existingCache,
        ConsoleProgressReporter reporter,
        CancellationToken cancellationToken)
    {
        if (settings.CachePolicy == FrequencyCachePolicy.SkipFrequencies)
            return Result<IReadOnlyDictionary<string, byte>?>.Ok(null);

        IReadOnlyList<string> corpusFiles = _fileLocator.GetCorpusFiles(settings.CorpusDirectory);
        CorpusFingerprint? currentFingerprint = corpusFiles.Count > 0
            ? FileLocator.ComputeCorpusFingerprint(settings.CorpusDirectory, corpusFiles)
            : null;

        if (settings.CachePolicy == FrequencyCachePolicy.ForceReuse)
        {
            if (existingCache is not null && existingCache.Frequencies.Count > 0)
                return Result<IReadOnlyDictionary<string, byte>?>.Ok(existingCache.Frequencies);

            return Error.NotFound("Cache.Unavailable", "ForceReuse was selected, but no valid frequency cache exists.");
        }

        if (settings.CachePolicy == FrequencyCachePolicy.Auto &&
            existingCache is not null &&
            existingCache.Frequencies.Count > 0 &&
            currentFingerprint.HasValue &&
            IsCacheMatch(existingCache, currentFingerprint.Value, settings))
        {
            _ui.ShowMessage($"Using verified frequency cache ({existingCache.Frequencies.Count:N0} words, matching corpus).");
            return Result<IReadOnlyDictionary<string, byte>?>.Ok(existingCache.Frequencies);
        }

        if (corpusFiles.Count == 0 || !currentFingerprint.HasValue)
        {
            if (settings.CachePolicy == FrequencyCachePolicy.Auto &&
                existingCache is not null &&
                existingCache.Frequencies.Count > 0)
            {
                _ui.ShowMessage($"No corpus specified; reusing existing cached frequencies ({existingCache.Frequencies.Count:N0} words).");
                return Result<IReadOnlyDictionary<string, byte>?>.Ok(existingCache.Frequencies);
            }

            return Result<IReadOnlyDictionary<string, byte>?>.Ok(null);
        }

        HashSet<string>? allowedForms = null;
        if (settings.FilterCorpusByDictionary)
        {
            _ui.ShowMessage("Extracting dictionary forms whitelist for zero-allocation corpus counting...");
            Result<HashSet<string>> extractResult = DictionaryFormExtractor.ExtractForms(
                settings.SourceFilePath,
                settings.LowercaseEntries,
                settings.NormalizeApostrophes,
                cancellationToken);

            if (extractResult.IsFailure)
                return extractResult.ToFailure<IReadOnlyDictionary<string, byte>?>();

            allowedForms = extractResult.Value;
            _ui.ShowMessage($"Whitelist ready: {allowedForms.Count:N0} unique dictionary forms.");
        }

        var analyzer = new CorpusAnalyzer();
        Result<IReadOnlyDictionary<string, long>> analyzeResult = analyzer.Analyze(
            corpusFiles,
            allowedForms,
            settings.NormalizeApostrophes,
            settings.MaxDegreeOfParallelism,
            reporter,
            cancellationToken);

        if (analyzeResult.IsFailure)
            return analyzeResult.ToFailure<IReadOnlyDictionary<string, byte>?>();

        var quantizer = new FrequencyQuantizer();
        Dictionary<string, byte> quantized = quantizer.Quantize(analyzeResult.Value);

        var payload = new FrequencyCachePayload
        {
            CorpusDirectory = currentFingerprint.Value.CorpusDirectory,
            FileCount = currentFingerprint.Value.FileCount,
            TotalBytes = currentFingerprint.Value.TotalBytes,
            LatestWriteUtc = currentFingerprint.Value.LatestWriteUtc,
            SourceDictionaryFile = Path.GetFileName(settings.SourceFilePath),
            FilteredByDictionary = settings.FilterCorpusByDictionary,
            LowercaseEntries = settings.LowercaseEntries,
            NormalizeApostrophes = settings.NormalizeApostrophes,
            CreatedUtc = DateTime.UtcNow,
            Frequencies = quantized
        };

        Result saveResult = _cacheManager.Save(
            FrequenciesCacheKey,
            payload,
            ConsoleJsonContext.Default.FrequencyCachePayload);

        if (saveResult.IsFailure)
            _ui.ShowWarning($"Could not persist frequency cache: {saveResult.Error.Description}");

        return Result<IReadOnlyDictionary<string, byte>?>.Ok(quantized);
    }

    private void RunVerification(string outputPath)
    {
        Result<DictionaryVerificationReport> verifyResult =
            LanguageAssetDeployer.VerifyDictionary(outputPath, LanguageCode.UkUa);

        if (verifyResult.IsFailure)
        {
            _ui.ShowError(verifyResult.Error);
            return;
        }

        DictionaryVerificationReport report = verifyResult.Value;
        _ui.ShowSuccess(
            $"Verification passed: loaded v{report.FormatVersion} in {report.LoadTimeMs:F1} ms " +
            $"({report.EntryCount:N0} forms, {report.LemmaCount:N0} lemmas, probes hit: [{string.Join(", ", report.SampleHits)}]).");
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
            _ui.ShowSuccess($"Deployed compiled dictionary to: {deployResult.Value}");
    }

    private FrequencyCachePayload? TryPeekCache()
    {
        if (!_cacheManager.Exists(FrequenciesCacheKey))
            return null;

        Result<FrequencyCachePayload> loadResult = _cacheManager.Load(
            FrequenciesCacheKey,
            ConsoleJsonContext.Default.FrequencyCachePayload);

        if (loadResult.IsSuccess && loadResult.Value.FileCount > 0)
            return loadResult.Value;

        return null;
    }

    private bool ShouldComputeOrLoadFrequencies(
        InteractiveCompileSettings settings,
        FrequencyCachePayload? existingCache)
    {
        if (settings.CachePolicy == FrequencyCachePolicy.SkipFrequencies)
            return false;

        if (settings.CachePolicy == FrequencyCachePolicy.ForceReuse && existingCache is not null)
            return true;

        IReadOnlyList<string> corpusFiles = _fileLocator.GetCorpusFiles(settings.CorpusDirectory);
        if (corpusFiles.Count > 0)
            return true;

        return settings.CachePolicy == FrequencyCachePolicy.Auto &&
               existingCache is not null &&
               existingCache.Frequencies.Count > 0;
    }

    private static string DescribeCacheStatus(
        InteractiveCompileSettings settings,
        FrequencyCachePayload? existingCache,
        CorpusFingerprint? currentFingerprint)
    {
        if (settings.CachePolicy == FrequencyCachePolicy.SkipFrequencies)
            return "Frequencies disabled";

        if (existingCache is null || existingCache.Frequencies.Count == 0)
            return "No valid cache";

        if (!currentFingerprint.HasValue)
            return $"Cached: {existingCache.Frequencies.Count:N0} words";

        return IsCacheMatch(existingCache, currentFingerprint.Value, settings)
            ? $"Valid match ({existingCache.Frequencies.Count:N0} words)"
            : "Stale / corpus or options changed -> will rebuild";
    }

    private static bool IsCacheMatch(
        FrequencyCachePayload cache,
        CorpusFingerprint current,
        InteractiveCompileSettings settings) =>
        string.Equals(cache.CorpusDirectory, current.CorpusDirectory, StringComparison.OrdinalIgnoreCase) &&
        cache.FileCount == current.FileCount &&
        cache.TotalBytes == current.TotalBytes &&
        cache.LatestWriteUtc == current.LatestWriteUtc &&
        cache.FilteredByDictionary == settings.FilterCorpusByDictionary &&
        cache.LowercaseEntries == settings.LowercaseEntries &&
        cache.NormalizeApostrophes == settings.NormalizeApostrophes;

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
