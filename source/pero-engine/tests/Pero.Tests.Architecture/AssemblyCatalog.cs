using System.Reflection;
using System.Runtime.CompilerServices;
using NetArchTest.Rules;
using Pero.Core.Identity;
using Pero.Engine;
using Pero.Formats.Dictionary;
using Pero.Host.Json;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Tools.Console;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Architecture;

internal static class AssemblyCatalog
{
    public static Assembly CoreAssembly { get; } = typeof(LanguageCode).Assembly;
    public static Assembly FormatsAssembly { get; } = typeof(FstBinaryHeaderV2).Assembly;
    public static Assembly EngineAssembly { get; } = typeof(PeroEngine).Assembly;
    public static Assembly CompilerAssembly { get; } = typeof(FstSerializer).Assembly;
    public static Assembly UkLanguageAssembly { get; } = typeof(UkrainianLanguagePack).Assembly;
    public static Assembly UkConsoleAssembly { get; } = typeof(Application).Assembly;
    public static Assembly HostJsonAssembly { get; } = typeof(JsonEngineHost).Assembly;

    public static Assembly[] AllSrcAssemblies { get; } =
    [
        CoreAssembly,
        FormatsAssembly,
        EngineAssembly,
        CompilerAssembly,
        UkLanguageAssembly,
        UkConsoleAssembly,
        HostJsonAssembly
    ];

    public static void AssertSuccess(TestResult result, string because)
    {
        string failing = result.FailingTypeNames is { Count: > 0 }
            ? string.Join(", ", result.FailingTypeNames)
            : "none";

        result.IsSuccessful.Should().BeTrue($"{because} Failing types: [{failing}]");
    }

    public static IEnumerable<Type> GetUserDefinedTypes(Assembly assembly) =>
        assembly.GetTypes()
            .Where(static t =>
                !t.IsNested &&
                !t.Name.StartsWith('<') &&
                !Attribute.IsDefined(t, typeof(CompilerGeneratedAttribute)));

    public static string FindEngineProjectRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        for (int depth = 0; depth < 12 && dir is not null; depth++)
        {
            string candidate = Path.Combine(dir.FullName, "PeroEngine.slnx");
            if (File.Exists(candidate))
                return dir.FullName;

            string monorepoCandidate = Path.Combine(dir.FullName, "source", "pero-engine", "PeroEngine.slnx");
            if (File.Exists(monorepoCandidate))
                return Path.Combine(dir.FullName, "source", "pero-engine");

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate 'PeroEngine.slnx' from test execution directory.");
    }
}
