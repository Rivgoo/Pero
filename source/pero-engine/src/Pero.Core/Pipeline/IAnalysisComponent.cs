using Pero.Core.Diagnostics;

namespace Pero.Core.Pipeline;

public interface IAnalysisComponent
{
    string Name { get; }
    AnalyzerPhase Phase { get; }
    IReadOnlyCollection<RuleDescriptor> SupportedRules { get; }
}
