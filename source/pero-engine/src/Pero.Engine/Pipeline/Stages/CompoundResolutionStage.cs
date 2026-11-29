using Pero.Core.Pipeline;
using Pero.Engine.Lexing;

namespace Pero.Engine.Pipeline.Stages;

public sealed class CompoundResolutionStage : IPipelineStage
{
    private readonly LexiconCompoundResolver _resolver;
    private readonly CompoundLookupPredicate _isKnownCompound;

    public CompoundResolutionStage(
        LexiconCompoundResolver resolver,
        CompoundLookupPredicate isKnownCompound)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(isKnownCompound);

        _resolver = resolver;
        _isKnownCompound = isKnownCompound;
    }

    public string Name => "CompoundResolution";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Tokens = _resolver.Resolve(
            context.NormalizedText,
            context.Tokens,
            _isKnownCompound,
            context.CancellationToken);
    }
}
