using Pero.Languages.Uk_UA.Tools.Console.Constants;

namespace Pero.Languages.Uk_UA.Tools.Console.Services;

public readonly record struct CorpusFingerprint(
    string CorpusDirectory,
    int FileCount,
    long TotalBytes,
    DateTime LatestWriteUtc);

public sealed class FileLocator
{
    private const string DefaultCorpusDirectoryName = "Corpus";

    public FileLocator(string baseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        BaseDirectory = Path.GetFullPath(baseDirectory);
    }

    public string BaseDirectory { get; }

    public IReadOnlyList<string> FindTextFiles() =>
        Directory.GetFiles(BaseDirectory, AppConstants.TextFileExtension);

    public IReadOnlyList<string> FindCompiledDictionaries()
    {
        string compiledDir = GetCompiledDirectoryPath();
        return Directory.Exists(compiledDir)
            ? Directory.GetFiles(compiledDir, AppConstants.DictionaryFileExtension)
            : [];
    }

    public IReadOnlyList<string> FindCompiledNgramModels()
    {
        string compiledDir = GetCompiledDirectoryPath();
        return Directory.Exists(compiledDir)
            ? Directory.GetFiles(compiledDir, AppConstants.NgramFileExtension)
            : [];
    }

    public IReadOnlyList<string> FindCompiledAnagramIndices()
    {
        string compiledDir = GetCompiledDirectoryPath();
        return Directory.Exists(compiledDir)
            ? Directory.GetFiles(compiledDir, AppConstants.AnagramFileExtension)
            : [];
    }

    public IReadOnlyList<string> GetCorpusFiles(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            return [];

        return Directory.GetFiles(directoryPath, AppConstants.TextFileExtension, SearchOption.AllDirectories);
    }

    public string? TryResolveCorpusDirectory()
    {
        string? fromBase = FindCorpusDirectoryInRoot(BaseDirectory, requireTextFiles: true);
        if (fromBase is not null)
            return fromBase;

        string? fromAppBase = FindCorpusDirectoryInRoot(AppContext.BaseDirectory, requireTextFiles: true);
        if (fromAppBase is not null)
            return fromAppBase;

        return FindCorpusDirectoryInRoot(BaseDirectory, requireTextFiles: false)
            ?? FindCorpusDirectoryInRoot(AppContext.BaseDirectory, requireTextFiles: false);
    }

    public static CorpusFingerprint ComputeCorpusFingerprint(string corpusDirectory, IReadOnlyList<string> corpusFiles)
    {
        long totalBytes = 0;
        DateTime latestWriteUtc = DateTime.MinValue;

        for (int i = 0; i < corpusFiles.Count; i++)
        {
            var info = new FileInfo(corpusFiles[i]);
            if (!info.Exists)
                continue;

            totalBytes += info.Length;
            if (info.LastWriteTimeUtc > latestWriteUtc)
                latestWriteUtc = info.LastWriteTimeUtc;
        }

        string normalizedDir = string.IsNullOrWhiteSpace(corpusDirectory)
            ? string.Empty
            : Path.GetFullPath(corpusDirectory);

        return new CorpusFingerprint(normalizedDir, corpusFiles.Count, totalBytes, latestWriteUtc);
    }

    public string GetOutputPath(string sourceFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFileName);

        string compiledDir = EnsureCompiledDirectory();
        string candidate = Path.GetFileName(sourceFileName.Trim());
        string extension = AppConstants.DictionaryFileExtension.TrimStart('*');

        if (!candidate.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            candidate = $"{Path.GetFileNameWithoutExtension(candidate)}{extension}";

        return Path.Combine(compiledDir, candidate);
    }

    public string GetNgramOutputPath(string? customFileName = null)
    {
        string compiledDir = EnsureCompiledDirectory();
        string candidate = string.IsNullOrWhiteSpace(customFileName)
            ? AppConstants.DefaultNgramFileName
            : Path.GetFileName(customFileName.Trim());

        string extension = AppConstants.NgramFileExtension.TrimStart('*');
        if (!candidate.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            candidate = $"{Path.GetFileNameWithoutExtension(candidate)}{extension}";

        return Path.Combine(compiledDir, candidate);
    }

    public string GetAnagramOutputPath(string? customFileName = null)
    {
        string compiledDir = EnsureCompiledDirectory();
        string candidate = string.IsNullOrWhiteSpace(customFileName)
            ? AppConstants.DefaultAnagramFileName
            : Path.GetFileName(customFileName.Trim());

        string extension = AppConstants.AnagramFileExtension.TrimStart('*');
        if (!candidate.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            candidate = $"{Path.GetFileNameWithoutExtension(candidate)}{extension}";

        return Path.Combine(compiledDir, candidate);
    }

    public string GetGeneratedTestsOutputPath() =>
        Path.Combine(EnsureCompiledDirectory(), AppConstants.DefaultGeneratedTestsFileName);

    public string GetCacheDirectoryPath()
    {
        string cacheDir = Path.Combine(BaseDirectory, AppConstants.CacheDirectoryName);
        Directory.CreateDirectory(cacheDir);
        return cacheDir;
    }

    public string GetCompiledDirectoryPath() =>
        Path.Combine(BaseDirectory, AppConstants.CompiledDirectoryName);

    public string? TryResolveUkrainianResourcesDirectory()
    {
        string? fromBase = WalkUpForRelativeDirectory(BaseDirectory, ["src", "languages", "Pero.Languages.Uk_UA", "Resources"])
            ?? WalkUpForRelativeDirectory(BaseDirectory, ["Pero.Languages.Uk_UA", "Resources"])
            ?? WalkUpForRelativeDirectory(BaseDirectory, ["source", "pero-engine", "src", "languages", "Pero.Languages.Uk_UA", "Resources"]);

        if (fromBase is not null)
            return fromBase;

        return WalkUpForRelativeDirectory(AppContext.BaseDirectory, ["src", "languages", "Pero.Languages.Uk_UA", "Resources"])
            ?? WalkUpForRelativeDirectory(AppContext.BaseDirectory, ["Pero.Languages.Uk_UA", "Resources"])
            ?? WalkUpForRelativeDirectory(AppContext.BaseDirectory, ["source", "pero-engine", "src", "languages", "Pero.Languages.Uk_UA", "Resources"]);
    }

    public string? TryResolveUkrainianBenchmarkTestsDirectory() =>
        WalkUpForUkrainianTestSubdirectory("Benchmarks");

    public string? TryResolveUkrainianSpellCheckTestsDirectory() =>
        WalkUpForUkrainianTestSubdirectory("SpellChecking");

    private string EnsureCompiledDirectory()
    {
        string compiledDir = GetCompiledDirectoryPath();
        Directory.CreateDirectory(compiledDir);
        return compiledDir;
    }

    private string? WalkUpForUkrainianTestSubdirectory(string leafFolder)
    {
        string? resolved = WalkUpForRelativeDirectory(
            BaseDirectory,
            ["tests", "languages", "Pero.Tests.Languages.Uk_UA", "TestCases", "uk-UA", leafFolder]);

        if (resolved is not null)
            return resolved;

        resolved = WalkUpForRelativeDirectory(
            BaseDirectory,
            ["source", "pero-engine", "tests", "languages", "Pero.Tests.Languages.Uk_UA", "TestCases", "uk-UA", leafFolder]);

        if (resolved is not null)
            return resolved;

        resolved = WalkUpForRelativeDirectory(
            AppContext.BaseDirectory,
            ["tests", "languages", "Pero.Tests.Languages.Uk_UA", "TestCases", "uk-UA", leafFolder]);

        if (resolved is not null)
            return resolved;

        return WalkUpForRelativeDirectory(
            AppContext.BaseDirectory,
            ["source", "pero-engine", "tests", "languages", "Pero.Tests.Languages.Uk_UA", "TestCases", "uk-UA", leafFolder]);
    }

    private static string? FindCorpusDirectoryInRoot(string rootDirectory, bool requireTextFiles)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory) || !Directory.Exists(rootDirectory))
            return null;

        string exactCandidate = Path.Combine(rootDirectory, DefaultCorpusDirectoryName);
        if (Directory.Exists(exactCandidate) && (!requireTextFiles || ContainsAnyTextFile(exactCandidate)))
            return Path.GetFullPath(exactCandidate);

        try
        {
            foreach (string subDir in Directory.EnumerateDirectories(rootDirectory))
            {
                string name = Path.GetFileName(subDir);
                if (string.Equals(name, DefaultCorpusDirectoryName, StringComparison.OrdinalIgnoreCase) &&
                    (!requireTextFiles || ContainsAnyTextFile(subDir)))
                {
                    return Path.GetFullPath(subDir);
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return null;
    }

    private static bool ContainsAnyTextFile(string directoryPath)
    {
        try
        {
            return Directory.EnumerateFiles(directoryPath, AppConstants.TextFileExtension, SearchOption.AllDirectories).Any();
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? WalkUpForRelativeDirectory(string startDirectory, string[] segments)
    {
        var current = new DirectoryInfo(Path.GetFullPath(startDirectory));

        for (int depth = 0; depth < 10 && current is not null; depth++)
        {
            string candidate = current.FullName;
            for (int s = 0; s < segments.Length; s++)
                candidate = Path.Combine(candidate, segments[s]);

            if (Directory.Exists(candidate))
                return candidate;

            current = current.Parent;
        }

        return null;
    }
}
