namespace Pero.Core.Resources;

/// <summary>
/// Host-agnostic abstraction for asynchronously opening binary and JSON linguistic assets.
/// </summary>
public interface IResourceProvider
{
    ValueTask<Stream?> OpenReadAsync(string resourceKey, CancellationToken cancellationToken = default);

    ValueTask<bool> ExistsAsync(string resourceKey, CancellationToken cancellationToken = default);
}
