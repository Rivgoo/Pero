using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline.Stages;

public sealed class PreTokenizationStage : IPipelineStage
{
    private readonly IPreTokenizer _preTokenizer;

    public PreTokenizationStage(IPreTokenizer preTokenizer)
    {
        ArgumentNullException.ThrowIfNull(preTokenizer);
        _preTokenizer = preTokenizer;
    }

    internal IPreTokenizer PreTokenizer => _preTokenizer;

    public string Name => "PreTokenization";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Fragments = _preTokenizer.Scan(context.NormalizedText, context.CancellationToken);
    }
}
