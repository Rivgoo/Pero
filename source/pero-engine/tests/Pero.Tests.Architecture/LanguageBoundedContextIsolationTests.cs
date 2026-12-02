using System.Text.Json.Serialization;
using NetArchTest.Rules;
using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Engine;
using Pero.Engine.Analysis;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Architecture;

public sealed class LanguageBoundedContextIsolationTests
{
    [Fact]
    public void UkTypesOtherThanLanguagePack_MustNotTouchAssemblyResourcesOrReflection()
    {
        TestResult resourceResult = Types.InAssembly(AssemblyCatalog.UkLanguageAssembly)
            .That()
            .DoNotHaveName(nameof(UkrainianLanguagePack))
            .ShouldNot()
            .HaveDependencyOn("Pero.Engine.Resources")
            .GetResult();

        AssemblyCatalog.AssertSuccess(
            resourceResult,
            "Ukrainian components and profiles must receive assets via IResourceProvider rather than referencing Pero.Engine.Resources.");

        // Source-generated JsonSerializerContext classes emit compile-time metadata referencing System.Reflection types without runtime reflection.
        TestResult reflectionResult = Types.InAssembly(AssemblyCatalog.UkLanguageAssembly)
            .That()
            .DoNotHaveName(nameof(UkrainianLanguagePack))
            .And()
            .DoNotInherit(typeof(JsonSerializerContext))
            .ShouldNot()
            .HaveDependencyOn("System.Reflection")
            .GetResult();

        AssemblyCatalog.AssertSuccess(
            reflectionResult,
            "Ukrainian components and profiles must not use System.Reflection directly.");
    }

    [Fact]
    public void UkAnalyzers_MustInheritBaseAnalyzerComponentAndBeSealed()
    {
        TestResult inheritResult = Types.InAssembly(AssemblyCatalog.UkLanguageAssembly)
            .That()
            .ImplementInterface(typeof(ISentenceAnalyzer))
            .Or()
            .ImplementInterface(typeof(IParagraphAnalyzer))
            .Or()
            .ImplementInterface(typeof(IDocumentAnalyzer))
            .Should()
            .Inherit(typeof(BaseAnalyzerComponent))
            .GetResult();

        AssemblyCatalog.AssertSuccess(inheritResult, "All Ukrainian analyzers must inherit from BaseAnalyzerComponent.");

        TestResult sealedResult = Types.InAssembly(AssemblyCatalog.UkLanguageAssembly)
            .That()
            .ImplementInterface(typeof(IAnalysisComponent))
            .And()
            .AreNotAbstract()
            .Should()
            .BeSealed()
            .GetResult();

        AssemblyCatalog.AssertSuccess(sealedResult, "All concrete Ukrainian analyzer implementations must be sealed.");
    }

    [Fact]
    public async Task UkrainianRuleCatalog_DefinesConsistentPrefixAndPriorities_AndMatchesInitializedRuntime()
    {
        UkrainianRuleCatalog.AllRules.Should().HaveCount(83);
        UkrainianRuleCatalog.AllRules.Select(static r => r.Id).Should().OnlyHaveUniqueItems();

        foreach (RuleDescriptor rule in UkrainianRuleCatalog.AllRules)
        {
            rule.Id.Value.Should().StartWith("UK_UA_");
            rule.ArbitrationPriority.Should().BeInRange(1, 99);
        }

        Type[] analyzerClasses = AssemblyCatalog.GetUserDefinedTypes(AssemblyCatalog.UkLanguageAssembly)
            .Where(static t => t.IsClass && !t.IsAbstract && typeof(IAnalysisComponent).IsAssignableFrom(t))
            .ToArray();

        analyzerClasses.Should().HaveCount(15);

        using var engine = new PeroEngine();
        engine.RegisterLanguagePack(new UkrainianLanguagePack()).AssertSuccess();
        LanguageInitializationReport initReport = (await engine.InitializeLanguageAsync(
            LanguageCode.UkUa,
            UkrainianLanguagePack.CreateEmbeddedResourceProvider())).AssertSuccess();

        initReport.Metadata.Rules.Should().BeEquivalentTo(UkrainianRuleCatalog.AllRules);
    }
}
