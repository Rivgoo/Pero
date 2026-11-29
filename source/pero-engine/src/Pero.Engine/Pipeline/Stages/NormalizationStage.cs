using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline.Stages;

public sealed class NormalizationStage : IPipelineStage
{
    private readonly ITextNormalizer _normalizer;

    public NormalizationStage(ITextNormalizer normalizer)
    {
        ArgumentNullException.ThrowIfNull(normalizer);
        _normalizer = normalizer;
    }

    public string Name => "Normalization";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        NormalizedTextResult result = _normalizer.Normalize(context.SourceText);
        context.NormalizedText = result.NormalizedText;
        context.SourceMap = result.SourceMap;
    }
}
