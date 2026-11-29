using Pero.Core.Document;

namespace Pero.Core.Pipeline;

public interface ISentenceAnalyzer : IAnalysisComponent
{
    void Analyze(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector);
}
