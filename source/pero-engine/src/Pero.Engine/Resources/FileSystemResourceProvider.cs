using Pero.Core.Resources;

namespace Pero.Engine.Resources;

/// <summary>
/// Local disk resource provider with path-traversal containment validation.
/// </summary>
public sealed class FileSystemResourceProvider : IResourceProvider
{
    private const int FileBufferSize = 4096;

    private readonly string _canonicalRootWithSeparator;
    private readonly StringComparison _pathComparison;

    public FileSystemResourceProvider(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);

        string fullRoot = Path.GetFullPath(rootDirectory);
        _canonicalRootWithSeparator = fullRoot.EndsWith(Path.DirectorySeparatorChar)
            ? fullRoot
            : fullRoot + Path.DirectorySeparatorChar;
        _pathComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
    }

    public ValueTask<Stream?> OpenReadAsync(string resourceKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryResolveSafePath(resourceKey, out string fullPath) || !File.Exists(fullPath))
            return ValueTask.FromResult<Stream?>(null);

        Stream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            FileBufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        return ValueTask.FromResult<Stream?>(stream);
    }

    public ValueTask<bool> ExistsAsync(string resourceKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);
        cancellationToken.ThrowIfCancellationRequested();

        bool exists = TryResolveSafePath(resourceKey, out string fullPath) && File.Exists(fullPath);
        return ValueTask.FromResult(exists);
    }

    private bool TryResolveSafePath(string resourceKey, out string fullPath)
    {
        fullPath = string.Empty;
        if (Path.IsPathRooted(resourceKey))
            return false;

        string relative = resourceKey.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        string candidate = Path.GetFullPath(Path.Combine(_canonicalRootWithSeparator, relative));

        if (!candidate.StartsWith(_canonicalRootWithSeparator, _pathComparison))
            return false;

        fullPath = candidate;
        return true;
    }
}
