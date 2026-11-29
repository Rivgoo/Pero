using System.Text;
using Pero.Core.Resources;

namespace Pero.Testing.Shared.Fakes;

/// <summary>
/// Configurable in-memory <see cref="IResourceProvider"/> supporting asset overlays,
/// explicit missing-resource masks, and injected I/O exceptions over any fallback provider.
/// </summary>
public sealed class InMemoryResourceProvider : IResourceProvider
{
    private readonly Dictionary<string, byte[]> _assets = new(StringComparer.Ordinal);
    private readonly HashSet<string> _missingKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _ioFailures = new(StringComparer.Ordinal);
    private IResourceProvider? _fallback;

    public InMemoryResourceProvider WithBytes(string resourceKey, byte[] content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);
        ArgumentNullException.ThrowIfNull(content);

        string key = NormalizeKey(resourceKey);
        _missingKeys.Remove(key);
        _ioFailures.Remove(key);
        _assets[key] = content;
        return this;
    }

    public InMemoryResourceProvider WithUtf8(string resourceKey, string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return WithBytes(resourceKey, Encoding.UTF8.GetBytes(content));
    }

    public InMemoryResourceProvider WithMissing(string resourceKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);

        string key = NormalizeKey(resourceKey);
        _assets.Remove(key);
        _ioFailures.Remove(key);
        _missingKeys.Add(key);
        return this;
    }

    public InMemoryResourceProvider WithIoFailure(string resourceKey, string errorMessage = "Simulated I/O failure.")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);

        string key = NormalizeKey(resourceKey);
        _assets.Remove(key);
        _missingKeys.Remove(key);
        _ioFailures[key] = errorMessage;
        return this;
    }

    public InMemoryResourceProvider WithFallback(IResourceProvider fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        _fallback = fallback;
        return this;
    }

    public ValueTask<Stream?> OpenReadAsync(string resourceKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);
        cancellationToken.ThrowIfCancellationRequested();

        string key = NormalizeKey(resourceKey);

        if (_ioFailures.TryGetValue(key, out string? error))
            throw new IOException(error);

        if (_missingKeys.Contains(key))
            return ValueTask.FromResult<Stream?>(null);

        if (_assets.TryGetValue(key, out byte[]? bytes))
            return ValueTask.FromResult<Stream?>(new MemoryStream(bytes, writable: false));

        return _fallback is not null
            ? _fallback.OpenReadAsync(resourceKey, cancellationToken)
            : ValueTask.FromResult<Stream?>(null);
    }

    public ValueTask<bool> ExistsAsync(string resourceKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);
        cancellationToken.ThrowIfCancellationRequested();

        string key = NormalizeKey(resourceKey);

        if (_missingKeys.Contains(key))
            return ValueTask.FromResult(false);

        if (_assets.ContainsKey(key) || _ioFailures.ContainsKey(key))
            return ValueTask.FromResult(true);

        return _fallback is not null
            ? _fallback.ExistsAsync(resourceKey, cancellationToken)
            : ValueTask.FromResult(false);
    }

    private static string NormalizeKey(string resourceKey) =>
        resourceKey.Trim().TrimStart('/', '\\').Replace('\\', '/');
}
