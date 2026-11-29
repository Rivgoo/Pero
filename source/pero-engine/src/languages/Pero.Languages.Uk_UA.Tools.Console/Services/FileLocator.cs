using Pero.Languages.Uk_UA.Tools.Console.Constants;

namespace Pero.Languages.Uk_UA.Tools.Console.Services;

public readonly record struct CorpusFingerprint(
    string CorpusDirectory,
    int FileCount,
    long TotalBytes,
    DateTime LatestWriteUtc);

public sealed class FileLocator
{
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

    public IReadOnlyList<string> GetCorpusFiles(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            return [];

        return Directory.GetFiles(directoryPath, AppConstants.TextFileExtension, SearchOption.AllDirectories);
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
        string? fromBase = WalkUpForUkrainianResources(BaseDirectory);
        if (fromBase is not null)
            return fromBase;

        return WalkUpForUkrainianResources(AppContext.BaseDirectory);
    }

    private string EnsureCompiledDirectory()
    {
        string compiledDir = GetCompiledDirectoryPath();
        Directory.CreateDirectory(compiledDir);
        return compiledDir;
    }

    private static string? WalkUpForUkrainianResources(string startDirectory)
    {
        var current = new DirectoryInfo(Path.GetFullPath(startDirectory));

        for (int depth = 0; depth < 8 && current is not null; depth++)
        {
            string direct = Path.Combine(current.FullName, "src", "languages", "Pero.Languages.Uk_UA", "Resources");
            if (Directory.Exists(direct))
                return direct;

            string sibling = Path.Combine(current.FullName, "Pero.Languages.Uk_UA", "Resources");
            if (Directory.Exists(sibling))
                return sibling;

            string fromRepoRoot = Path.Combine(
                current.FullName,
                "source",
                "pero-engine",
                "src",
                "languages",
                "Pero.Languages.Uk_UA",
                "Resources");
            if (Directory.Exists(fromRepoRoot))
                return fromRepoRoot;

            current = current.Parent;
        }

        return null;
    }
}
