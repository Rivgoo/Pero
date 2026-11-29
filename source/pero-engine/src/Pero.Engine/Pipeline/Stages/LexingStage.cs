using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline.Stages;

public sealed class LexingStage : IPipelineStage
{
    private readonly ILexer _lexer;

    public LexingStage(ILexer lexer)
    {
        ArgumentNullException.ThrowIfNull(lexer);
        _lexer = lexer;
    }

    public string Name => "Lexing";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Tokens = _lexer.Tokenize(context.Fragments, context.CancellationToken);
    }
}
