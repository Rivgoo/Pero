using Pero.Core.Common.Results;
using Pero.Core.Diagnostics;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Lexicon;
using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Core.Resources;
using Pero.Engine.Arbitration;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Lexing;
using Pero.Engine.Normalization;
using Pero.Engine.Pipeline;
using Pero.Engine.PreTokenization;
using Pero.Engine.Runtime;
using Pero.Engine.Structure;
using Pero.Engine.Structure.Rules;
using Pero.Testing.Shared.Builders;

namespace Pero.Testing.Shared.Fakes;

/// <summary>
/// Configurable in-memory <see cref="ILanguagePack"/> test double for verifying <see cref="Engine.PeroEngine"/>
/// initialization locking, concurrency, failure recovery, warnings, and catalog reporting.
/// </summary>
public sealed class StubLanguagePack : ILanguagePack
{
    private int _buildInvocationCount;

    public StubLanguagePack(
        LanguageCode? code = null,
        string nativeName = "Stub Language",
        LanguageCapabilities capabilities = LanguageCapabilities.SpellCheck | LanguageCapabilities.GrammarAndStyle | LanguageCapabilities.Morphology | LanguageCapabilities.UserLexicon)
    {
        Code = code ?? LanguageCode.EnUs;
        NativeName = nativeName;
        Capabilities = capabilities;
    }

    public LanguageCode Code { get; }
    public string NativeName { get; }
    public LanguageCapabilities Capabilities { get; }
    public int BuildInvocationCount => Volatile.Read(ref _buildInvocationCount);
    public Func<IResourceProvider, IPeroLogger, CancellationToken, Task<Result<ILanguageRuntime>>>? CustomRuntimeBuilder { get; init; }
    public Action<LanguagePipelineBuilder>? ConfigurePipeline { get; init; }
    public IReadOnlyList<RuleDescriptor> Rules { get; init; } = [];
    public IReadOnlyList<EngineWarning> Warnings { get; init; } = [];
    public FakeMorphologicalLexicon<SyntheticMorphologyTag> BaseLexicon { get; } = new();

    public async Task<Result<ILanguageRuntime>> BuildRuntimeAsync(
        IResourceProvider resourceProvider,
        IPeroLogger logger,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resourceProvider);
        ArgumentNullException.ThrowIfNull(logger);
        cancellationToken.ThrowIfCancellationRequested();

        Interlocked.Increment(ref _buildInvocationCount);

        if (CustomRuntimeBuilder is not null)
            return await CustomRuntimeBuilder(resourceProvider, logger, cancellationToken).ConfigureAwait(false);

        var compositeLexicon = new CompositeLexicon<SyntheticMorphologyTag>(BaseLexicon);
        var structureOptions = new StructuralBreakOptions(
            new HashSet<string>(StringComparer.Ordinal) { ".", "!", "?" },
            new HashSet<string>(StringComparer.Ordinal) { "\"", ")" });

        var builder = new LanguagePipelineBuilder()
            .UseNormalizer(new StandardTextNormalizer())
            .UsePreTokenizer(new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault()))
            .UseLexer(new FiniteStateLexer())
            .UseStructureBuilder(new HierarchicalDocumentBuilder(structureOptions, [new PunctuationBoundaryRule()]))
            .UseArbiter(new DiagnosticArbiter());

        ConfigurePipeline?.Invoke(builder);

        Result<CompiledPipeline> pipelineResult = builder.Build();
        if (pipelineResult.IsFailure)
            return pipelineResult.ToFailure<ILanguageRuntime>();

        var metadata = new LanguageMetadata(
            Code,
            NativeName,
            Capabilities,
            BaseLexicon.Metadata,
            BigramCount: 0,
            TrigramCount: 0,
            Rules);

        Dictionary<RuleId, RuleDescriptor> catalog = Rules.ToDictionary(static r => r.Id);
        var runtimeOptions = new LanguageRuntimeOptions<SyntheticMorphologyTag>(
            metadata,
            catalog,
            pipelineResult.Value,
            compositeLexicon,
            Warnings);

        return Result<ILanguageRuntime>.Ok(new LanguageRuntime<SyntheticMorphologyTag>(runtimeOptions));
    }
}
