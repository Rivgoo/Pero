namespace Pero.Core.Pipeline;

public interface IPipelineStage
{
    string Name { get; }

    void Execute(IPipelineContext context);
}
