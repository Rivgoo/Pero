using Pero.Languages.Uk_UA.Tools.Console.Commands;
using Pero.Languages.Uk_UA.Tools.Console.Constants;

namespace Pero.Languages.Uk_UA.Tools.Console.Models;

public enum TestGenerationMode
{
    StratifiedBenchmarks = 0,
    LegacySpellingSuite = 1
}

public sealed class InteractiveGenerateTestsSettings
{
    public TestGenerationMode Mode { get; set; } = TestGenerationMode.StratifiedBenchmarks;
    public required string DictionaryPath { get; set; }
    public string CorpusDirectory { get; set; } = string.Empty;
    public required string OutputDirectory { get; set; }
    public int StratifiedCasesPerBucket { get; set; } = 40;
    public int LegacyTargetCases { get; set; } = 1_000;
    public int MaxCasesPerFilePerPass { get; set; } = 2;
    public int Seed { get; set; } = 2026;
    public bool DeployToTests { get; set; }

    public static InteractiveGenerateTestsSettings CreateDefault(
        string dictionaryPath,
        string? detectedCorpusDirectory,
        string defaultOutputDirectory) =>
        new()
        {
            Mode = TestGenerationMode.StratifiedBenchmarks,
            DictionaryPath = dictionaryPath,
            CorpusDirectory = detectedCorpusDirectory ?? string.Empty,
            OutputDirectory = defaultOutputDirectory,
            StratifiedCasesPerBucket = 40,
            LegacyTargetCases = 1_000,
            MaxCasesPerFilePerPass = 2,
            Seed = 2026,
            DeployToTests = false
        };

    public string ResolveLegacyOutputPath() =>
        Path.Combine(OutputDirectory, AppConstants.DefaultGeneratedTestsFileName);

    public string ResolveStratifiedBenchmarkOutputPath() =>
        Path.Combine(OutputDirectory, GenerateTestsCommand.MasterBenchmarkFileName);

    public string ResolveNegativeImmunityOutputPath() =>
        Path.Combine(OutputDirectory, GenerateTestsCommand.NegativeImmunityFileName);
}
