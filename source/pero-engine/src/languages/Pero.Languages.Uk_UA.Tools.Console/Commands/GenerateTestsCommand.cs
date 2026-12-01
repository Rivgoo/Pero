using System.Globalization;
using System.Text.Json;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Engine.Data.Fst;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Constants;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Serialization;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Languages.Uk_UA.Tools.Console.Services.Typo;
using Pero.Languages.Uk_UA.Tools.Console.UI;

namespace Pero.Languages.Uk_UA.Tools.Console.Commands;

/// <summary>
/// Interactive and headless generator for both Phase 6 Stratified Benchmark suites
/// (<c>uk_UA_typo_benchmark_v1.json</c> + <c>uk_UA_negative_immunity_v1.json</c>) and
/// Legacy Spelling suites (<c>generated_spell_tests.json</c>), powered by <see cref="MultiFileCorpusHarvester"/>,
/// automatic <c>Corpus</c> folder discovery, and live <see cref="ConsoleProgressReporter"/> dashboards.
/// </summary>
public sealed class GenerateTestsCommand
{
    public const string MasterBenchmarkFileName = "uk_UA_typo_benchmark_v1.json";
    public const string NegativeImmunityFileName = "uk_UA_negative_immunity_v1.json";

    private readonly ConsoleInterface _ui;
    private readonly FileLocator _fileLocator;
    private readonly CacheManager _cacheManager;

    public GenerateTestsCommand(ConsoleInterface ui, FileLocator fileLocator)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(fileLocator);

        _ui = ui;
        _fileLocator = fileLocator;
        _cacheManager = new CacheManager(fileLocator.BaseDirectory);
    }

    public void Execute()
    {
        _ui.ShowHeader("Generate Multi-File Typographical Benchmarks & Spell-Check Suites");

        IReadOnlyList<string> dictFiles = ResolveAvailableDictionaries();
        if (dictFiles.Count == 0)
        {
            _ui.ShowError("No compiled morphological dictionary (.perodic) found. Compile a dictionary first.");
            _ui.WaitForKey();
            return;
        }

        List<string> dictNames = [.. dictFiles.Select(static f => $"{Path.GetFileName(f)} ({ConsoleProgressRenderer.FormatBytes(new FileInfo(f).Length)})")];
        string selectedDictPath = dictFiles.Count == 1
            ? dictFiles[0]
            : dictFiles[_ui.SelectOption("Select a v2 dictionary for vocabulary validation", dictNames)];

        string? autoCorpus = _fileLocator.TryResolveCorpusDirectory();
        if (autoCorpus is not null)
            _ui.ShowSuccess($"Auto-detected 'Corpus' directory in launch root: {autoCorpus}");

        string? initialCorpus = autoCorpus ?? TryGetCachedCorpusDirectory();
        string defaultOutputDir = _fileLocator.GetCompiledDirectoryPath();
        Directory.CreateDirectory(defaultOutputDir);

        InteractiveGenerateTestsSettings settings = InteractiveGenerateTestsSettings.CreateDefault(
            selectedDictPath,
            initialCorpus,
            defaultOutputDir);

        if (string.IsNullOrWhiteSpace(settings.CorpusDirectory) ||
            _fileLocator.GetCorpusFiles(settings.CorpusDirectory).Count == 0)
        {
            string prompted = _ui.PromptWithDefault("Enter path to corpus directory", settings.CorpusDirectory);
            if (!string.IsNullOrWhiteSpace(prompted))
                settings.CorpusDirectory = Path.GetFullPath(prompted);
        }

        if (!RunInteractiveConfiguration(settings, autoCorpus))
            return;

        if (settings.Mode == TestGenerationMode.StratifiedBenchmarks)
            ExecuteStratifiedGeneration(settings);
        else
            ExecuteLegacyGeneration(settings);

        _ui.WaitForKey();
    }

    public static int ExecuteBatchBenchmarks(
        string dictionaryPath,
        string corpusDirectory,
        string outputDirectory,
        int casesPerBucket = 40,
        int seed = 2026)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dictionaryPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(corpusDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        Result<FstMorphologicalLexicon<UkMorphologyTag>> loadResult = LoadDictionary(dictionaryPath);
        if (loadResult.IsFailure)
        {
            System.Console.Error.WriteLine($"[ERROR] {loadResult.Error}");
            return 1;
        }

        string[] corpusFiles = Directory.Exists(corpusDirectory)
            ? Directory.GetFiles(corpusDirectory, AppConstants.TextFileExtension, SearchOption.AllDirectories)
            : [];

        if (corpusFiles.Length == 0)
        {
            System.Console.Error.WriteLine($"[ERROR] No .txt corpus files found in '{corpusDirectory}'.");
            return 1;
        }

        var harvester = new MultiFileCorpusHarvester(loadResult.Value);
        var reporter = new ConsoleProgressReporter(ConsoleProgressReporter.CreateTestGenerationPhaseWeights());
        Result<StratifiedHarvestSummary> harvestResult;

        try
        {
            harvestResult = harvester.HarvestStratified(
                corpusFiles,
                casesPerBucket,
                maxCasesPerFilePerPass: 2,
                seed,
                reporter);

            if (harvestResult.IsFailure)
            {
                reporter.Complete();
                System.Console.Error.WriteLine($"[ERROR] {harvestResult.Error}");
                return 1;
            }

            StratifiedHarvestSummary summary = harvestResult.Value;
            reporter.Report(new TestGenerationProgress(
                TestGenerationPhase.WritingOutput,
                PassNumber: 1,
                corpusFiles.Length,
                corpusFiles.Length,
                summary.DistinctContributingFiles,
                summary.BenchmarkSuite.Cases.Count,
                summary.BenchmarkSuite.Cases.Count,
                summary.NegativeSuite.Cases.Count,
                summary.NegativeSuite.Cases.Count,
                GC.GetTotalMemory(forceFullCollection: false)));

            Directory.CreateDirectory(outputDirectory);
            string benchmarkPath = Path.Combine(outputDirectory, MasterBenchmarkFileName);
            string negativePath = Path.Combine(outputDirectory, NegativeImmunityFileName);

            File.WriteAllText(
                benchmarkPath,
                JsonSerializer.Serialize(summary.BenchmarkSuite, ConsoleJsonContext.RelaxedContext.GeneratedTypoBenchmarkSuite));
            File.WriteAllText(
                negativePath,
                JsonSerializer.Serialize(summary.NegativeSuite, ConsoleJsonContext.RelaxedContext.GeneratedNegativeImmunitySuite));

            reporter.Report(new TestGenerationProgress(
                TestGenerationPhase.Completed,
                PassNumber: 1,
                corpusFiles.Length,
                corpusFiles.Length,
                summary.DistinctContributingFiles,
                summary.BenchmarkSuite.Cases.Count,
                summary.BenchmarkSuite.Cases.Count,
                summary.NegativeSuite.Cases.Count,
                summary.NegativeSuite.Cases.Count,
                GC.GetTotalMemory(forceFullCollection: false)));

            System.Console.WriteLine(
                $"[OK] Generated {summary.BenchmarkSuite.Cases.Count:N0} stratified benchmark cases -> '{benchmarkPath}' " +
                $"and {summary.NegativeSuite.Cases.Count:N0} negative immunity cases -> '{negativePath}' " +
                $"across {summary.DistinctContributingFiles:N0}/{summary.TotalCorpusFiles:N0} distinct corpus files in {summary.Elapsed.TotalSeconds:F2} s.");
            return 0;
        }
        finally
        {
            reporter.Complete();
        }
    }

    private bool RunInteractiveConfiguration(
        InteractiveGenerateTestsSettings settings,
        string? autoDetectedCorpusDir)
    {
        while (true)
        {
            _ui.ShowHeader("Generate Corpus Typographical Tests — Settings");

            IReadOnlyList<string> corpusFiles = _fileLocator.GetCorpusFiles(settings.CorpusDirectory);
            CorpusFingerprint? corpusFp = corpusFiles.Count > 0
                ? FileLocator.ComputeCorpusFingerprint(settings.CorpusDirectory, corpusFiles)
                : null;

            bool isAutoDetected = autoDetectedCorpusDir is not null &&
                                  string.Equals(settings.CorpusDirectory, autoDetectedCorpusDir, StringComparison.OrdinalIgnoreCase);
            string autoBadge = isAutoDetected ? " [Auto-detected 'Corpus']" : string.Empty;

            string corpusDisplay = corpusFp.HasValue
                ? $"{settings.CorpusDirectory} ({corpusFp.Value.FileCount:N0} files, {ConsoleProgressRenderer.FormatBytes(corpusFp.Value.TotalBytes)}){autoBadge}"
                : (string.IsNullOrWhiteSpace(settings.CorpusDirectory)
                    ? "<Not configured>"
                    : $"{settings.CorpusDirectory} [0 .txt files found]{autoBadge}");

            string outputSummary = settings.Mode == TestGenerationMode.StratifiedBenchmarks
                ? $"{settings.OutputDirectory} ({MasterBenchmarkFileName} + {NegativeImmunityFileName})"
                : settings.ResolveLegacyOutputPath();

            string countLine = settings.Mode == TestGenerationMode.StratifiedBenchmarks
                ? $"Cases Per Strategy Bucket  : {settings.StratifiedCasesPerBucket}  [40 buckets -> ~{settings.StratifiedCasesPerBucket * 40:N0} bench + ~{Math.Max(40, settings.StratifiedCasesPerBucket * 4):N0} neg]"
                : $"Target Total Test Cases    : {settings.LegacyTargetCases:N0}  [Default: 1,000]";

            string? testDeployDir = settings.Mode == TestGenerationMode.StratifiedBenchmarks
                ? _fileLocator.TryResolveUkrainianBenchmarkTestsDirectory()
                : _fileLocator.TryResolveUkrainianSpellCheckTestsDirectory();
            string deployDisplay = testDeployDir ?? "<Test project directory not found>";

            _ui.ShowMessage($"  1. Generation Mode            : {settings.Mode}");
            _ui.ShowMessage($"  2. Vocabulary Lexicon         : {Path.GetFileName(settings.DictionaryPath)}");
            _ui.ShowMessage($"  3. Corpus Directory           : {corpusDisplay}");
            _ui.ShowMessage($"  4. Output Destination         : {outputSummary}");
            _ui.ShowMessage($"  5. {countLine}");
            _ui.ShowMessage($"  6. Max Cases / File / Pass    : {settings.MaxCasesPerFilePerPass}  [Default: 2 | Enforces multi-file diversity]");
            _ui.ShowMessage($"  7. Deterministic RNG Seed     : {settings.Seed}  [Default: 2026]");
            _ui.ShowMessage($"  8. Deploy to Uk_UA Test Suite : {settings.DeployToTests}  [Target: {deployDisplay}]");
            _ui.ShowMessage(new string('-', 80));

            string? choice = _ui.PromptInput("[Enter] Start Generation | [1-8] Edit Setting | [R] Reset Defaults | [C] Cancel");
            if (string.IsNullOrWhiteSpace(choice))
            {
                if (corpusFiles.Count == 0)
                {
                    _ui.ShowError("Please configure a valid Corpus Directory containing .txt files (Option 3).");
                    _ui.WaitForKey();
                    continue;
                }

                return true;
            }

            string trimmed = choice.Trim();
            if (trimmed.Equals("c", StringComparison.OrdinalIgnoreCase))
                return false;

            if (trimmed.Equals("r", StringComparison.OrdinalIgnoreCase))
            {
                settings = InteractiveGenerateTestsSettings.CreateDefault(
                    settings.DictionaryPath,
                    autoDetectedCorpusDir ?? TryGetCachedCorpusDirectory(),
                    _fileLocator.GetCompiledDirectoryPath());
                continue;
            }

            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int option))
                EditGeneratorSetting(settings, option, testDeployDir);
        }
    }

    private void EditGeneratorSetting(
        InteractiveGenerateTestsSettings settings,
        int option,
        string? testDeployDir)
    {
        switch (option)
        {
            case 1:
                settings.Mode = _ui.PromptEnum("Test Generation Mode", settings.Mode);
                break;

            case 2:
                IReadOnlyList<string> dicts = ResolveAvailableDictionaries();
                if (dicts.Count > 0)
                {
                    List<string> names = [.. dicts.Select(static f => Path.GetFileName(f))];
                    settings.DictionaryPath = dicts[_ui.SelectOption("Select dictionary", names)];
                }
                break;

            case 3:
                string defaultDir = string.IsNullOrWhiteSpace(settings.CorpusDirectory)
                    ? (_fileLocator.TryResolveCorpusDirectory() ?? TryGetCachedCorpusDirectory() ?? string.Empty)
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

            case 4:
                string outDir = _ui.PromptWithDefault("Output directory", settings.OutputDirectory);
                if (!string.IsNullOrWhiteSpace(outDir))
                    settings.OutputDirectory = Path.GetFullPath(outDir);
                break;

            case 5:
                if (settings.Mode == TestGenerationMode.StratifiedBenchmarks)
                    settings.StratifiedCasesPerBucket = _ui.PromptForInteger("Target cases per strategy bucket (40 buckets)", 2, 1_000, settings.StratifiedCasesPerBucket);
                else
                    settings.LegacyTargetCases = _ui.PromptForInteger("Total legacy test cases to generate", 20, 100_000, settings.LegacyTargetCases);
                break;

            case 6:
                settings.MaxCasesPerFilePerPass = _ui.PromptForInteger("Max cases harvested per file per pass", 1, 20, settings.MaxCasesPerFilePerPass);
                break;

            case 7:
                settings.Seed = _ui.PromptForInteger("Deterministic RNG seed", 1, 9_999_999, settings.Seed);
                break;

            case 8:
                if (testDeployDir is null)
                {
                    _ui.ShowWarning("Could not locate Pero.Tests.Languages.Uk_UA/TestCases/uk-UA directory.");
                    _ui.WaitForKey();
                }
                else
                {
                    settings.DeployToTests = _ui.PromptYesNo($"Copy generated JSON files directly to '{testDeployDir}'?", settings.DeployToTests);
                }
                break;
        }
    }

    private void ExecuteStratifiedGeneration(InteractiveGenerateTestsSettings settings)
    {
        _ui.ShowHeader("Generating Stratified Multi-File Typographical Benchmark Suite...");
        _ui.ShowMessage($"Loading dictionary: {Path.GetFileName(settings.DictionaryPath)}...");

        Result<FstMorphologicalLexicon<UkMorphologyTag>> loadResult = LoadDictionary(settings.DictionaryPath);
        if (loadResult.IsFailure)
        {
            _ui.ShowError(loadResult.Error);
            return;
        }

        FstMorphologicalLexicon<UkMorphologyTag> lexicon = loadResult.Value;
        _ui.ShowSuccess($"Vocabulary loaded ({lexicon.Metadata.EntryCount:N0} forms).");

        IReadOnlyList<string> corpusFiles = _fileLocator.GetCorpusFiles(settings.CorpusDirectory);
        var harvester = new MultiFileCorpusHarvester(lexicon);
        var reporter = new ConsoleProgressReporter(ConsoleProgressReporter.CreateTestGenerationPhaseWeights());

        Result<StratifiedHarvestSummary>? harvestResult = null;
        string benchmarkPath = settings.ResolveStratifiedBenchmarkOutputPath();
        string negativePath = settings.ResolveNegativeImmunityOutputPath();

        _ui.ExecuteWithCancellation(ct =>
        {
            harvestResult = harvester.HarvestStratified(
                corpusFiles,
                settings.StratifiedCasesPerBucket,
                settings.MaxCasesPerFilePerPass,
                settings.Seed,
                reporter,
                ct);

            if (harvestResult.IsFailure)
                return;

            StratifiedHarvestSummary summary = harvestResult.Value;
            reporter.Report(new TestGenerationProgress(
                TestGenerationPhase.WritingOutput,
                PassNumber: 1,
                corpusFiles.Count,
                corpusFiles.Count,
                summary.DistinctContributingFiles,
                summary.BenchmarkSuite.Cases.Count,
                summary.BenchmarkSuite.Cases.Count,
                summary.NegativeSuite.Cases.Count,
                summary.NegativeSuite.Cases.Count,
                GC.GetTotalMemory(forceFullCollection: false)));

            Directory.CreateDirectory(settings.OutputDirectory);
            File.WriteAllText(
                benchmarkPath,
                JsonSerializer.Serialize(summary.BenchmarkSuite, ConsoleJsonContext.RelaxedContext.GeneratedTypoBenchmarkSuite));
            File.WriteAllText(
                negativePath,
                JsonSerializer.Serialize(summary.NegativeSuite, ConsoleJsonContext.RelaxedContext.GeneratedNegativeImmunitySuite));

            reporter.Report(new TestGenerationProgress(
                TestGenerationPhase.Completed,
                PassNumber: 1,
                corpusFiles.Count,
                corpusFiles.Count,
                summary.DistinctContributingFiles,
                summary.BenchmarkSuite.Cases.Count,
                summary.BenchmarkSuite.Cases.Count,
                summary.NegativeSuite.Cases.Count,
                summary.NegativeSuite.Cases.Count,
                GC.GetTotalMemory(forceFullCollection: false)));
        });

        reporter.Complete();

        if (harvestResult is null)
            return;

        if (harvestResult.IsFailure)
        {
            _ui.ShowError(harvestResult.Error);
            return;
        }

        StratifiedHarvestSummary finalSummary = harvestResult.Value;
        long benchBytes = File.Exists(benchmarkPath) ? new FileInfo(benchmarkPath).Length : 0L;
        long negBytes = File.Exists(negativePath) ? new FileInfo(negativePath).Length : 0L;

        _ui.ShowSuccess($"\nStratified benchmark generation finished in {ConsoleProgressRenderer.FormatDuration(finalSummary.Elapsed)} ({finalSummary.Elapsed.TotalSeconds:F2} s).");
        _ui.ShowMessage("--- Phase 6 Multi-File Benchmark Statistics ---");
        _ui.ShowMessage($"Benchmark File:        {benchmarkPath} ({ConsoleProgressRenderer.FormatBytes(benchBytes)})");
        _ui.ShowMessage($"Negative File:         {negativePath} ({ConsoleProgressRenderer.FormatBytes(negBytes)})");
        _ui.ShowMessage($"Benchmark Cases:       {finalSummary.BenchmarkSuite.Cases.Count:N0}");
        _ui.ShowMessage($"Negative Immunity:     {finalSummary.NegativeSuite.Cases.Count:N0}");
        _ui.ShowMessage($"Distinct Corpus Files: {finalSummary.DistinctContributingFiles:N0} / {finalSummary.TotalCorpusFiles:N0} files sampled");
        _ui.ShowMessage("--- Per-Domain Distribution ---");

        foreach ((string domain, int count) in finalSummary.DomainCounts.OrderBy(static kv => kv.Key, StringComparer.Ordinal))
            _ui.ShowMessage($"  Domain {domain,-3} : {count,5:N0} cases");

        _ui.ShowMessage("-----------------------------------------------");

        if (settings.DeployToTests)
        {
            string? targetDir = _fileLocator.TryResolveUkrainianBenchmarkTestsDirectory();
            if (targetDir is not null)
            {
                LanguageAssetDeployer.DeployArtifact(benchmarkPath, Path.Combine(targetDir, MasterBenchmarkFileName));
                LanguageAssetDeployer.DeployArtifact(negativePath, Path.Combine(targetDir, NegativeImmunityFileName));
                _ui.ShowSuccess($"Deployed both benchmark JSON files to: {targetDir}");
            }
        }
    }

    private void ExecuteLegacyGeneration(InteractiveGenerateTestsSettings settings)
    {
        _ui.ShowHeader("Generating Legacy Multi-File Spell-Check Suite...");
        _ui.ShowMessage($"Loading dictionary: {Path.GetFileName(settings.DictionaryPath)}...");

        Result<FstMorphologicalLexicon<UkMorphologyTag>> loadResult = LoadDictionary(settings.DictionaryPath);
        if (loadResult.IsFailure)
        {
            _ui.ShowError(loadResult.Error);
            return;
        }

        FstMorphologicalLexicon<UkMorphologyTag> lexicon = loadResult.Value;
        _ui.ShowSuccess($"Vocabulary loaded ({lexicon.Metadata.EntryCount:N0} forms).");

        IReadOnlyList<string> corpusFiles = _fileLocator.GetCorpusFiles(settings.CorpusDirectory);
        var harvester = new MultiFileCorpusHarvester(lexicon);
        var reporter = new ConsoleProgressReporter(ConsoleProgressReporter.CreateTestGenerationPhaseWeights());

        Result<LegacyHarvestSummary>? harvestResult = null;
        string outPath = settings.ResolveLegacyOutputPath();

        _ui.ExecuteWithCancellation(ct =>
        {
            harvestResult = harvester.HarvestLegacy(
                corpusFiles,
                settings.LegacyTargetCases,
                settings.MaxCasesPerFilePerPass,
                settings.Seed,
                reporter,
                ct);

            if (harvestResult.IsFailure)
                return;

            LegacyHarvestSummary summary = harvestResult.Value;
            reporter.Report(new TestGenerationProgress(
                TestGenerationPhase.WritingOutput,
                PassNumber: 1,
                corpusFiles.Count,
                corpusFiles.Count,
                summary.DistinctContributingFiles,
                summary.Suite.Cases.Count,
                settings.LegacyTargetCases,
                0,
                0,
                GC.GetTotalMemory(forceFullCollection: false)));

            Directory.CreateDirectory(settings.OutputDirectory);
            string json = JsonSerializer.Serialize(summary.Suite, ConsoleJsonContext.RelaxedContext.SpellingTestSuite);
            File.WriteAllText(outPath, json);

            reporter.Report(new TestGenerationProgress(
                TestGenerationPhase.Completed,
                PassNumber: 1,
                corpusFiles.Count,
                corpusFiles.Count,
                summary.DistinctContributingFiles,
                summary.Suite.Cases.Count,
                settings.LegacyTargetCases,
                0,
                0,
                GC.GetTotalMemory(forceFullCollection: false)));
        });

        reporter.Complete();

        if (harvestResult is null)
            return;

        if (harvestResult.IsFailure)
        {
            _ui.ShowError(harvestResult.Error);
            return;
        }

        LegacyHarvestSummary finalSummary = harvestResult.Value;
        long outBytes = File.Exists(outPath) ? new FileInfo(outPath).Length : 0L;

        _ui.ShowSuccess($"\nLegacy suite generation finished in {ConsoleProgressRenderer.FormatDuration(finalSummary.Elapsed)} ({finalSummary.Elapsed.TotalSeconds:F2} s).");
        _ui.ShowMessage("--- Legacy Spell-Check Suite Statistics ---");
        _ui.ShowMessage($"Output File:           {outPath} ({ConsoleProgressRenderer.FormatBytes(outBytes)})");
        _ui.ShowMessage($"Generated Cases:       {finalSummary.Suite.Cases.Count:N0}");
        _ui.ShowMessage($"Distinct Corpus Files: {finalSummary.DistinctContributingFiles:N0} / {finalSummary.TotalCorpusFiles:N0} files sampled");
        _ui.ShowMessage("--- Category Distribution ---");

        foreach ((string cat, int count) in finalSummary.CategoryCounts.OrderByDescending(static kv => kv.Value))
            _ui.ShowMessage($"  {cat,-42} : {count,5:N0}");

        _ui.ShowMessage("-------------------------------------------");

        if (settings.DeployToTests)
        {
            string? targetDir = _fileLocator.TryResolveUkrainianSpellCheckTestsDirectory();
            if (targetDir is not null)
            {
                string deployedPath = Path.Combine(targetDir, AppConstants.DefaultGeneratedTestsFileName);
                LanguageAssetDeployer.DeployArtifact(outPath, deployedPath);
                _ui.ShowSuccess($"Deployed legacy suite to: {deployedPath}");
            }
        }
    }

    private IReadOnlyList<string> ResolveAvailableDictionaries()
    {
        IReadOnlyList<string> dictFiles = _fileLocator.FindCompiledDictionaries();
        if (dictFiles.Count > 0)
            return dictFiles;

        string? resDir = _fileLocator.TryResolveUkrainianResourcesDirectory();
        string? embedded = resDir is not null ? Path.Combine(resDir, AppConstants.DefaultDictionaryFileName) : null;
        return embedded is not null && File.Exists(embedded) ? [embedded] : [];
    }

    private string? TryGetCachedCorpusDirectory()
    {
        if (!_cacheManager.Exists("frequencies"))
            return null;

        Result<FrequencyCachePayload> cacheResult = _cacheManager.Load(
            "frequencies",
            ConsoleJsonContext.Default.FrequencyCachePayload);

        return cacheResult.IsSuccess && Directory.Exists(cacheResult.Value.CorpusDirectory)
            ? cacheResult.Value.CorpusDirectory
            : null;
    }

    private static Result<FstMorphologicalLexicon<UkMorphologyTag>> LoadDictionary(string dictionaryPath)
    {
        try
        {
            var decoder = new UkMorphologyDecoder();
            using var stream = new FileStream(dictionaryPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return FstMorphologicalLexicon.Load(stream, decoder, LanguageCode.UkUa);
        }
        catch (IOException ex)
        {
            return Pero.Tools.Compiler.Errors.CompilerErrors.IoFailure(dictionaryPath, ex.Message);
        }
    }
}
