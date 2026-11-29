using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Languages.Uk_UA.Tools.Console.Constants;

namespace Pero.Languages.Uk_UA.Tools.Console.Services;

public sealed class CacheManager
{
    private readonly string _cacheDirectory;

    public CacheManager(string baseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        _cacheDirectory = Path.Combine(baseDirectory, AppConstants.CacheDirectoryName);
        Directory.CreateDirectory(_cacheDirectory);
    }

    public Result Save<T>(string key, T data, JsonTypeInfo<T> jsonTypeInfo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        string path = ResolvePath(key);

        try
        {
            using FileStream stream = File.Create(path);
            JsonSerializer.Serialize(stream, data, jsonTypeInfo);
            return Result.Ok();
        }
        catch (IOException ex)
        {
            return Error.ResourceUnavailable("Cache.WriteFailed", "Failed to save cache '{0}': {1}", key, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Error.ResourceUnavailable("Cache.AccessDenied", "Access denied saving cache '{0}': {1}", key, ex.Message);
        }
    }

    public Result<T> Load<T>(string key, JsonTypeInfo<T> jsonTypeInfo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        string path = ResolvePath(key);
        if (!File.Exists(path))
            return Error.NotFound("Cache.NotFound", "Cache entry '{0}' does not exist.", key);

        try
        {
            using FileStream stream = File.OpenRead(path);
            T? deserialized = JsonSerializer.Deserialize(stream, jsonTypeInfo);
            if (deserialized is null)
                return Error.Format("Cache.NullPayload", "Cache entry '{0}' deserialized to null.", key);

            return Result<T>.Ok(deserialized);
        }
        catch (JsonException ex)
        {
            return Error.Format("Cache.CorruptedJson", "Cache entry '{0}' contains invalid JSON: {1}", key, ex.Message);
        }
        catch (IOException ex)
        {
            return Error.ResourceUnavailable("Cache.ReadFailed", "Failed to read cache '{0}': {1}", key, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Error.ResourceUnavailable("Cache.AccessDenied", "Access denied reading cache '{0}': {1}", key, ex.Message);
        }
    }

    public bool Exists(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return File.Exists(ResolvePath(key));
    }

    private string ResolvePath(string key) =>
        Path.Combine(_cacheDirectory, $"{key}.json");
}
