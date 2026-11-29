using Pero.Core.Resources;
using Pero.Engine.Resources;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Engine.Resources;

public sealed class ResourceProvidersTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "pero-tests", Guid.NewGuid().ToString("N"));
    private readonly string _outsideSecretFile;

    public ResourceProvidersTests()
    {
        Directory.CreateDirectory(Path.Combine(_tempRoot, "sub"));
        File.WriteAllText(Path.Combine(_tempRoot, "sub", "data.txt"), "disk-payload");

        string parentDir = Path.GetDirectoryName(_tempRoot)!;
        _outsideSecretFile = Path.Combine(parentDir, $"secret_{Guid.NewGuid():N}.txt");
        File.WriteAllText(_outsideSecretFile, "do-not-read");
    }

    [Fact]
    public async Task AssemblyResourceProvider_ResolvesExactSlashAndPrefixedManifestKeys()
    {
        var provider = new AssemblyResourceProvider(typeof(ResourceProvidersTests).Assembly, "Pero.Tests.Engine.Resources");

        (await provider.ExistsAsync("embedded_sample.txt")).Should().BeTrue();
        (await provider.ExistsAsync("Pero.Tests.Engine.Resources.embedded_sample.txt")).Should().BeTrue();
        (await provider.ExistsAsync("missing_resource.txt")).Should().BeFalse();

        await using Stream? stream = await provider.OpenReadAsync("embedded_sample.txt");
        stream.Should().NotBeNull();
        using var reader = new StreamReader(stream!);
        (await reader.ReadToEndAsync()).Trim().Should().Be("pero-embedded-v2");

        var slashProvider = new AssemblyResourceProvider(typeof(ResourceProvidersTests).Assembly, "Pero.Tests.Engine");
        (await slashProvider.ExistsAsync("/Resources/embedded_sample.txt")).Should().BeTrue();

        await using Stream? missing = await provider.OpenReadAsync("nonexistent.bin");
        missing.Should().BeNull();
    }

    [Fact]
    public async Task FileSystemResourceProvider_ReadsRelativeAssets_AndBlocksPathTraversalAndRootedPaths()
    {
        var provider = new FileSystemResourceProvider(_tempRoot);

        (await provider.ExistsAsync("sub/data.txt")).Should().BeTrue();
        await using (Stream? valid = await provider.OpenReadAsync(@"sub\data.txt"))
        {
            valid.Should().NotBeNull();
            using var reader = new StreamReader(valid!);
            (await reader.ReadToEndAsync()).Should().Be("disk-payload");
        }

        string secretFileName = Path.GetFileName(_outsideSecretFile);
        (await provider.ExistsAsync($"../{secretFileName}")).Should().BeFalse();
        (await provider.ExistsAsync($"sub/../../{secretFileName}")).Should().BeFalse();
        (await provider.ExistsAsync(_outsideSecretFile)).Should().BeFalse();

        await using (Stream? traversal = await provider.OpenReadAsync($"../{secretFileName}"))
            traversal.Should().BeNull();

        await using (Stream? rooted = await provider.OpenReadAsync(_outsideSecretFile))
            rooted.Should().BeNull();
    }

    [Fact]
    public async Task CompositeResourceProvider_ResolvesFirstMatchingSourceAndEnforcesGuards()
    {
        ((Action)(() => _ = new CompositeResourceProvider())).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => _ = new CompositeResourceProvider([null!]))).Should().ThrowExactly<ArgumentNullException>();

        var primary = new InMemoryResourceProvider().WithUtf8("key.json", "primary-override");
        var secondary = new InMemoryResourceProvider()
            .WithUtf8("key.json", "secondary-default")
            .WithUtf8("only-secondary.json", "from-secondary");

        var composite = new CompositeResourceProvider(primary, secondary);

        (await composite.ExistsAsync("only-secondary.json")).Should().BeTrue();
        (await composite.ExistsAsync("missing.json")).Should().BeFalse();

        await using Stream? overridden = await composite.OpenReadAsync("key.json");
        using var r1 = new StreamReader(overridden!);
        (await r1.ReadToEndAsync()).Should().Be("primary-override");

        await using Stream? fallback = await composite.OpenReadAsync("only-secondary.json");
        using var r2 = new StreamReader(fallback!);
        (await r2.ReadToEndAsync()).Should().Be("from-secondary");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);

        if (File.Exists(_outsideSecretFile))
            File.Delete(_outsideSecretFile);
    }
}
