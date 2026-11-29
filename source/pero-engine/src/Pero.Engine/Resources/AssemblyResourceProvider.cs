using System.Collections.Frozen;
using System.Reflection;
using Pero.Core.Resources;

namespace Pero.Engine.Resources;

/// <summary>
/// Embedded assembly manifest resource provider supporting logical relative keys via optional namespace prefixing.
/// </summary>
public sealed class AssemblyResourceProvider : IResourceProvider
{
    private readonly Assembly _assembly;
    private readonly string? _resourcePrefix;
    private readonly FrozenSet<string> _manifestNames;

    public AssemblyResourceProvider(Assembly assembly, string? resourcePrefix = null)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        _assembly = assembly;
        _resourcePrefix = string.IsNullOrWhiteSpace(resourcePrefix)
            ? null
            : resourcePrefix.Trim().Trim('.');
        _manifestNames = assembly.GetManifestResourceNames().ToFrozenSet(StringComparer.Ordinal);
    }

    public ValueTask<Stream?> OpenReadAsync(string resourceKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);
        cancellationToken.ThrowIfCancellationRequested();

        string? resolved = ResolveManifestName(resourceKey);
        Stream? stream = resolved is not null ? _assembly.GetManifestResourceStream(resolved) : null;
        return ValueTask.FromResult(stream);
    }

    public ValueTask<bool> ExistsAsync(string resourceKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);
        cancellationToken.ThrowIfCancellationRequested();

        return ValueTask.FromResult(ResolveManifestName(resourceKey) is not null);
    }

    private string? ResolveManifestName(string resourceKey)
    {
        if (_manifestNames.Contains(resourceKey))
            return resourceKey;

        string normalized = resourceKey.Trim().TrimStart('/', '\\').Replace('/', '.').Replace('\\', '.');
        if (_manifestNames.Contains(normalized))
            return normalized;

        if (_resourcePrefix is not null)
        {
            string prefixed = $"{_resourcePrefix}.{normalized}";
            if (_manifestNames.Contains(prefixed))
                return prefixed;
        }

        return null;
    }
}
