using Pero.Core.Diagnostics;
using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline.Stages;

/// <summary>
/// Executes <see cref="AnalyzerPhase.PostSpelling"/> document, paragraph, and sentence analyzers.
/// </summary>
public sealed class PostSpellingAnalysisStage : IPipelineStage
{
    private readonly IReadOnlyList<IAnalysisComponent> _components;

    public PostSpellingAnalysisStage(IEnumerable<IAnalysisComponent> components)
    {
        ArgumentNullException.ThrowIfNull(components);
        _components = components.ToArray();
    }

    internal IReadOnlyList<IAnalysisComponent> Components => _components;

    public string Name => "PostSpellingAnalysis";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (_components.Count == 0)
            return;

        AnalyzerStageExecutor.ExecuteComponents(_components, context);
    }
}
