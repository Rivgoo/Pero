using System.Reflection;
using NetArchTest.Rules;
using Pero.Core.Languages;
using Pero.Core.Lexicon;
using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Core.Resources;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Components.Disambiguation;

namespace Pero.Tests.Architecture;

public sealed class CleanCodeConventionFitnessTests
{
    private static readonly Type[] _serviceContractInterfaces =
    [
        typeof(IPipelineStage),
        typeof(ITextFragmentDetector),
        typeof(ISpellingHeuristic),
        typeof(ISentenceBoundaryRule),
        typeof(IDisambiguationRule),
        typeof(IAnalysisComponent),
        typeof(ISpellChecker),
        typeof(ITextNormalizer),
        typeof(IPreTokenizer),
        typeof(ILexer),
        typeof(IDocumentStructureBuilder),
        typeof(IMorphologyEnricher),
        typeof(IDiagnosticArbiter),
        typeof(IResourceProvider),
        typeof(IPeroLogger),
        typeof(ITelemetryCollector),
        typeof(ILanguagePack),
        typeof(ILanguageRuntime),
        typeof(IUserLexicon)
    ];

    [Fact]
    public void AllInterfacesAcrossAllSrcAssemblies_MustStartWithCapitalI()
    {
        TestResult result = Types.InAssemblies(AssemblyCatalog.AllSrcAssemblies)
            .That()
            .AreInterfaces()
            .Should()
            .HaveNameStartingWith("I")
            .GetResult();

        AssemblyCatalog.AssertSuccess(result, "Every interface in Pero must follow the .NET 'I' prefix standard [NAME-04].");
    }

    [Fact]
    public void CoreDomain_MustNotContainVagueManagerOrHelperClassNames()
    {
        TestResult result = Types.InAssembly(AssemblyCatalog.CoreAssembly)
            .ShouldNot()
            .HaveNameEndingWith("Manager")
            .And()
            .NotHaveNameEndingWith("Helper")
            .GetResult();

        AssemblyCatalog.AssertSuccess(result, "Pero.Core must use precise Computational Linguistics Ubiquitous Language [STRAT-02].");
    }

    [Fact]
    public void ConcreteLeafServiceImplementations_MustBeSealed()
    {
        var unsealedLeafTypes = new List<string>();

        foreach (Assembly assembly in AssemblyCatalog.AllSrcAssemblies)
        {
            Type[] allAssemblyTypes = AssemblyCatalog.GetUserDefinedTypes(assembly).ToArray();

            foreach (Type candidate in allAssemblyTypes)
            {
                if (!candidate.IsClass || candidate.IsAbstract)
                    continue;

                bool implementsServiceContract = _serviceContractInterfaces.Any(contract => contract.IsAssignableFrom(candidate));
                if (!implementsServiceContract)
                    continue;

                bool hasDerivedSubclass = allAssemblyTypes.Any(other => other != candidate && other.IsSubclassOf(candidate));
                if (!hasDerivedSubclass && !candidate.IsSealed)
                    unsealedLeafTypes.Add(candidate.FullName ?? candidate.Name);
            }
        }

        unsealedLeafTypes.Should().BeEmpty("All concrete leaf pipeline stages, detectors, analyzers, heuristics, and providers must be sealed.");
    }
}
