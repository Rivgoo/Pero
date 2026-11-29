using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Core.Observability;
using Pero.Core.Resources;

namespace Pero.Core.Languages;

/// <summary>
/// Entry point for a self-contained language Bounded Context.
/// </summary>
public interface ILanguagePack
{
    LanguageCode Code { get; }
    string NativeName { get; }
    LanguageCapabilities Capabilities { get; }

    Task<Result<ILanguageRuntime>> BuildRuntimeAsync(
        IResourceProvider resourceProvider,
        IPeroLogger logger,
        CancellationToken cancellationToken = default);
}
