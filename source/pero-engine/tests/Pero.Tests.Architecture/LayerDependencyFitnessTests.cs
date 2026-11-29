using System.Xml.Linq;
using NetArchTest.Rules;

namespace Pero.Tests.Architecture;

public sealed class LayerDependencyFitnessTests
{
    private static readonly string[] _coreForbiddenDependencies =
    [
        "Pero.Formats",
        "Pero.Engine",
        "Pero.Tools.Compiler",
        "Pero.Host.Json",
        "Pero.WasmHost",
        "Pero.Languages",
        "System.Text.Json",
        "Microsoft.",
        "System.Runtime.InteropServices.JavaScript"
    ];

    private static readonly string[] _formatsForbiddenDependencies =
    [
        "Pero.Core",
        "Pero.Engine",
        "Pero.Tools.Compiler",
        "Pero.Host.Json",
        "Pero.WasmHost",
        "Pero.Languages",
        "System.Text.Json",
        "Microsoft.",
        "System.Runtime.InteropServices.JavaScript"
    ];

    private static readonly string[] _engineForbiddenDependencies =
    [
        "Pero.Languages",
        "Pero.Tools.Compiler",
        "Pero.Host.Json",
        "Pero.WasmHost",
        "System.Runtime.InteropServices.JavaScript"
    ];

    private static readonly string[] _compilerForbiddenDependencies =
    [
        "Pero.Engine",
        "Pero.Languages",
        "Pero.Host.Json",
        "Pero.WasmHost",
        "System.Runtime.InteropServices.JavaScript"
    ];

    private static readonly string[] _ukLanguageForbiddenDependencies =
    [
        "Pero.Tools.Compiler",
        "Pero.Languages.Uk_UA.Tools.Console",
        "Pero.Host.Json",
        "Pero.WasmHost",
        "System.Runtime.InteropServices.JavaScript"
    ];

    private static readonly string[] _hostJsonForbiddenDependencies =
    [
        "Pero.WasmHost",
        "Pero.Tools.Compiler",
        "Pero.Languages.Uk_UA.Tools.Console",
        "System.Runtime.InteropServices.JavaScript"
    ];

    [Fact]
    public void Core_MustHaveZeroExternalAndSiblingDependencies()
    {
        TestResult result = Types.InAssembly(AssemblyCatalog.CoreAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(_coreForbiddenDependencies)
            .GetResult();

        AssemblyCatalog.AssertSuccess(result, "Pero.Core must remain a zero-dependency Domain & Ports core.");
    }

    [Fact]
    public void Formats_MustHaveZeroEngineAndCompilerDependencies()
    {
        TestResult result = Types.InAssembly(AssemblyCatalog.FormatsAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(_formatsForbiddenDependencies)
            .GetResult();

        AssemblyCatalog.AssertSuccess(result, "Pero.Formats must remain an isolated binary wire specification.");
    }

    [Fact]
    public void Engine_MustRemainLanguageAndHostAgnostic()
    {
        TestResult result = Types.InAssembly(AssemblyCatalog.EngineAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(_engineForbiddenDependencies)
            .GetResult();

        AssemblyCatalog.AssertSuccess(result, "Pero.Engine must not couple to concrete languages, compilers, or host adapters.");
    }

    [Fact]
    public void Compiler_MustRemainDecoupledFromEngineLanguagesAndHosts()
    {
        TestResult result = Types.InAssembly(AssemblyCatalog.CompilerAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(_compilerForbiddenDependencies)
            .GetResult();

        AssemblyCatalog.AssertSuccess(result, "Pero.Tools.Compiler must depend inward only on Pero.Core and Pero.Formats.");
    }

    [Fact]
    public void UkrainianLanguagePack_MustNotDependOnCompilerToolsOrHosts()
    {
        TestResult result = Types.InAssembly(AssemblyCatalog.UkLanguageAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(_ukLanguageForbiddenDependencies)
            .GetResult();

        AssemblyCatalog.AssertSuccess(result, "Language bounded contexts must never depend on offline compilers or host layers.");
    }

    [Fact]
    public void HostJson_MustRemainPlatformAgnosticWithoutWasmOrCompilerDependencies()
    {
        TestResult result = Types.InAssembly(AssemblyCatalog.HostJsonAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(_hostJsonForbiddenDependencies)
            .GetResult();

        AssemblyCatalog.AssertSuccess(result, "Pero.Host.Json must remain free of JSExport/WASM SDK and offline compiler references.");
    }

    [Fact]
    public void WasmHostCsproj_EnforcesCleanCompositionDependenciesAndPublishGuards()
    {
        string csprojPath = Path.Combine(
            AssemblyCatalog.FindEngineProjectRoot(),
            "src",
            "Pero.WasmHost",
            "Pero.WasmHost.csproj");

        XDocument doc = XDocument.Load(csprojPath);
        XElement root = doc.Root!;

        root.Attribute("Sdk")?.Value.Should().Be("Microsoft.NET.Sdk.WebAssembly");

        string[] projectRefs = root.Descendants("ProjectReference")
            .Select(static e => Path.GetFileNameWithoutExtension(e.Attribute("Include")?.Value ?? string.Empty))
            .ToArray();

        projectRefs.Should().Contain(["Pero.Core", "Pero.Engine", "Pero.Host.Json", "Pero.Languages.Uk_UA"]);
        projectRefs.Should().NotContain(static name =>
            name.Contains("Compiler", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Console", StringComparison.OrdinalIgnoreCase));

        root.Descendants("PublishTrimmed").Select(static e => e.Value).Should().Contain("true");
        root.Descendants("AllowUnsafeBlocks").Should().HaveCount(1);

        string[] deleteFiles = root.Descendants("Delete")
            .Select(static e => e.Attribute("Files")?.Value ?? string.Empty)
            .ToArray();

        deleteFiles.Should().Contain("@(DeleteFiles)", "FilterOutputFiles target must preserve valid MSBuild @(DeleteFiles) syntax");
    }
}
