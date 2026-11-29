using Pero.Core.Common.Guards;
using Pero.Core.Resources;

namespace Pero.Engine.Resources;

/// <summary>
/// Chains multiple <see cref="IResourceProvider"/> sources in precedence order (e.g., user overrides before embedded assets).
/// </summary>
public sealed class CompositeResourceProvider : IResourceProvider
{
    private readonly IResourceProvider[] _providers;

    public CompositeResourceProvider(params IReadOnlyList<IResourceProvider> providers)
    {
        Guard.NotNullOrEmpty(providers);

        _providers = new IResourceProvider[providers.Count];
        for (int i = 0; i < providers.Count; i++)
        {
            ArgumentNullException.ThrowIfNull(providers[i]);
            _providers[i] = providers[i];
        }
    }

    public async ValueTask<Stream?> OpenReadAsync(string resourceKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);

        foreach (IResourceProvider provider in _providers)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Stream? stream = await provider.OpenReadAsync(resourceKey, cancellationToken).ConfigureAwait(false);
            if (stream is not null)
                return stream;
        }

        return null;
    }

    public async ValueTask<bool> ExistsAsync(string resourceKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);

        foreach (IResourceProvider provider in _providers)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await provider.ExistsAsync(resourceKey, cancellationToken).ConfigureAwait(false))
                return true;
        }

        return false;
    }
}
