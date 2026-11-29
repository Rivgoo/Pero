using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Engine;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Languages.Uk_UA.Fixtures;

/// <summary>
/// Shared assembly/collection fixture loading the compiled Ukrainian v2 FST dictionary and N-gram model
/// exactly once across all integration and golden rule tests.
/// </summary>
public sealed class UkrainianEngineFixture : IDisposable
{
    public UkrainianEngineFixture()
    {
        Engine = new PeroEngine();
        Engine.RegisterLanguagePack(new UkrainianLanguagePack()).AssertSuccess();

        InitializationReport = Engine.InitializeLanguageAsync(
            LanguageCode.UkUa,
            UkrainianLanguagePack.CreateEmbeddedResourceProvider()).GetAwaiter().GetResult().AssertSuccess();
    }

    public PeroEngine Engine { get; }
    public LanguageInitializationReport InitializationReport { get; }
    public LanguageMetadata Metadata => InitializationReport.Metadata;

    public void Dispose() => Engine.Dispose();
}
