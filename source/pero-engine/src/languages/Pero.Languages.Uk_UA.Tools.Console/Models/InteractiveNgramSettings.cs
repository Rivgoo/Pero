using Pero.Core.Identity;
using Pero.Formats.Ngrams;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Tools.Console.Constants;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Tools.Compiler.Models;

namespace Pero.Languages.Uk_UA.Tools.Console.Models;

public sealed class InteractiveNgramSettings
{
    public required string DictionaryPath { get; set; }
    public required string CorpusDirectory { get; set; }
    public required string OutputPath { get; set; }
    public int MinBigramFrequency { get; set; } = 10;
    public int MinTrigramFrequency { get; set; } = 7;
    public NgramBoundaryMode BoundaryMode { get; set; } = NgramBoundaryMode.StrictWordContiguous;
    public NgramQuantizationMode QuantizationMode { get; set; } = NgramQuantizationMode.AdaptiveCorpusMax;
    public double MinAdaptiveMaxLog { get; set; } = 10.0;
    public double FixedAssumedMaxLog { get; set; } = NgramFormatConstants.DefaultMaxLogCount;
    public bool NormalizeApostrophes { get; set; } = true;
    public int MaxDegreeOfParallelism { get; set; } = Environment.ProcessorCount;
    public int MemorySpillBudgetMb { get; set; } = 2_048;
    public int MaxOpenMergeStreams { get; set; } = 64;
    public required string TempDirectory { get; set; }
    public bool VerifyAfterBuild { get; set; } = true;
    public bool DeployToLanguagePack { get; set; }

    public static InteractiveNgramSettings CreateDefault(
        string dictionaryPath,
        string corpusDirectory,
        string defaultOutputPath,
        string defaultTempDir,
        SystemMemoryProfile memoryProfile) =>
        new()
        {
            DictionaryPath = dictionaryPath,
            CorpusDirectory = corpusDirectory,
            OutputPath = defaultOutputPath,
            MinBigramFrequency = 10,
            MinTrigramFrequency = 7,
            BoundaryMode = NgramBoundaryMode.StrictWordContiguous,
            QuantizationMode = NgramQuantizationMode.AdaptiveCorpusMax,
            MinAdaptiveMaxLog = 10.0,
            FixedAssumedMaxLog = NgramFormatConstants.DefaultMaxLogCount,
            NormalizeApostrophes = true,
            MaxDegreeOfParallelism = memoryProfile.ProcessorCount,
            MemorySpillBudgetMb = memoryProfile.RecommendedSpillBudgetMb,
            MaxOpenMergeStreams = 64,
            TempDirectory = defaultTempDir,
            VerifyAfterBuild = true,
            DeployToLanguagePack = false
        };

    public NgramBuildOptions ToNgramBuildOptions() =>
        new()
        {
            Language = LanguageCode.UkUa,
            OutputPath = OutputPath,
            TempDirectory = TempDirectory,
            MinBigramFrequency = MinBigramFrequency,
            MinTrigramFrequency = MinTrigramFrequency,
            BoundaryMode = BoundaryMode,
            QuantizationMode = QuantizationMode,
            MinAdaptiveMaxLog = MinAdaptiveMaxLog,
            AssumedMaxLog = FixedAssumedMaxLog,
            MaxMemoryUsageBytes = (long)MemorySpillBudgetMb * 1024L * 1024L,
            NormalizeApostrophes = NormalizeApostrophes,
            MaxDegreeOfParallelism = MaxDegreeOfParallelism,
            MaxOpenMergeStreams = MaxOpenMergeStreams,
            NormalizationCulture = UkrainianLexer.UkCulture
        };

    public string ResolveDeployTargetFileName() => AppConstants.DefaultNgramFileName;
}
