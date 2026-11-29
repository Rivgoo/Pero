using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pero.Testing.Shared.Loaders;

/// <summary>
/// Strict-schema JSON loader failing immediately on unknown properties so silent test-case typos never hide regressions.
/// </summary>
public static class JsonLoader
{
    private static readonly JsonSerializerOptions _options = CreateOptions();

    public static IEnumerable<(TSuite Suite, string FileName)> Load<TSuite>(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        string directory = ResolveDirectory(relativePath);
        string[] files = Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories);

        if (files.Length == 0)
            throw new FileNotFoundException($"No .json files found in directory: {directory}");

        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        foreach (string file in files)
        {
            string fileName = Path.GetFileName(file);
            TSuite suite = DeserializeFile<TSuite>(file, fileName);
            yield return (suite, fileName);
        }
    }

    public static TSuite LoadSingle<TSuite>(string relativeFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeFilePath);

        string fullPath = ResolveFile(relativeFilePath);
        return DeserializeFile<TSuite>(fullPath, Path.GetFileName(fullPath));
    }

    private static TSuite DeserializeFile<TSuite>(string fullPath, string fileName)
    {
        string json = File.ReadAllText(fullPath);

        try
        {
            TSuite? suite = JsonSerializer.Deserialize<TSuite>(json, _options);
            return suite ?? throw new InvalidOperationException($"JSON file '{fileName}' deserialized to null.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Failed to parse JSON file '{fileName}': {ex.Message}", ex);
        }
    }

    private static string ResolveDirectory(string relativePath)
    {
        string baseDir = AppContext.BaseDirectory;
        string fullPath = Path.GetFullPath(Path.Combine(baseDir, relativePath));
        if (Directory.Exists(fullPath))
            return fullPath;

        string candidate = Path.GetFullPath(Path.Combine(baseDir, "../../../", relativePath));
        if (Directory.Exists(candidate))
            return candidate;

        throw new DirectoryNotFoundException(
            $"Test data directory not found at '{fullPath}' or '{candidate}'. Ensure CopyToOutputDirectory is enabled.");
    }

    private static string ResolveFile(string relativeFilePath)
    {
        string baseDir = AppContext.BaseDirectory;
        string fullPath = Path.GetFullPath(Path.Combine(baseDir, relativeFilePath));
        if (File.Exists(fullPath))
            return fullPath;

        string candidate = Path.GetFullPath(Path.Combine(baseDir, "../../../", relativeFilePath));
        if (File.Exists(candidate))
            return candidate;

        throw new FileNotFoundException($"Test data file not found at '{fullPath}' or '{candidate}'.", relativeFilePath);
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };

        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
