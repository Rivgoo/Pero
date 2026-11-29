using Pero.Core.Identity;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Tools.Console.Constants;
using Pero.Tools.Compiler.Models;

namespace Pero.Languages.Uk_UA.Tools.Console.Models;

public enum FrequencyCachePolicy
{
    Auto = 0,
    ForceRebuild = 1,
    ForceReuse = 2,
    SkipFrequencies = 3
}

public sealed class InteractiveCompileSettings
{
    public required string SourceFilePath { get; set; }
    public required string OutputPath { get; set; }
    public string CorpusDirectory { get; set; } = string.Empty;
    public FrequencyCachePolicy CachePolicy { get; set; } = FrequencyCachePolicy.Auto;
    public bool FilterCorpusByDictionary { get; set; } = true;
    public bool LowercaseEntries { get; set; } = true;
    public bool NormalizeApostrophes { get; set; } = true;
    public bool SkipMalformedLines { get; set; } = true;
    public int MaxDegreeOfParallelism { get; set; } = Environment.ProcessorCount;
    public bool VerifyAfterBuild { get; set; } = true;
    public bool DeployToLanguagePack { get; set; }

    public static InteractiveCompileSettings CreateDefault(
        string sourceFilePath,
        string defaultOutputPath,
        string? detectedCorpusDirectory = null) =>
        new()
        {
            SourceFilePath = sourceFilePath,
            OutputPath = defaultOutputPath,
            CorpusDirectory = detectedCorpusDirectory ?? string.Empty,
            CachePolicy = FrequencyCachePolicy.Auto,
            FilterCorpusByDictionary = true,
            LowercaseEntries = true,
            NormalizeApostrophes = true,
            SkipMalformedLines = true,
            MaxDegreeOfParallelism = Environment.ProcessorCount,
            VerifyAfterBuild = true,
            DeployToLanguagePack = false
        };

    public FstBuildOptions ToFstBuildOptions() =>
        new(
            LanguageCode.UkUa,
            skipMalformedLines: SkipMalformedLines,
            lowercaseEntries: LowercaseEntries,
            normalizationCulture: UkrainianLexer.UkCulture,
            normalizeApostrophes: NormalizeApostrophes);

    public string ResolveDeployTargetFileName() => AppConstants.DefaultDictionaryFileName;
}
