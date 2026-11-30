using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline.Stages;

public sealed class DocumentStructureStage : IPipelineStage
{
    private readonly IDocumentStructureBuilder _structureBuilder;

    public DocumentStructureStage(IDocumentStructureBuilder structureBuilder)
    {
        ArgumentNullException.ThrowIfNull(structureBuilder);
        _structureBuilder = structureBuilder;
    }

    internal IDocumentStructureBuilder StructureBuilder => _structureBuilder;

    public string Name => "DocumentStructure";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.NullableDocument = _structureBuilder.Build(
            context.SourceText,
            context.NormalizedText,
            context.SourceMap,
            context.Tokens,
            context.Fragments,
            context.CancellationToken);
    }
}
