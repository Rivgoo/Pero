using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline.Stages;

public sealed class MorphologyStage : IPipelineStage
{
    private readonly IMorphologyEnricher _enricher;

    public MorphologyStage(IMorphologyEnricher enricher)
    {
        ArgumentNullException.ThrowIfNull(enricher);
        _enricher = enricher;
    }

    public string Name => "Morphology";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _enricher.Enrich(context.Document, context.UserLexicon, context.CancellationToken);
    }
}
