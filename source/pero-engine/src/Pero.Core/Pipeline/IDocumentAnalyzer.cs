using Pero.Core.Document;

namespace Pero.Core.Pipeline;

public interface IDocumentAnalyzer : IAnalysisComponent
{
    void Analyze(AnalyzedDocument document, IAnalysisContext context, IDiagnosticCollector collector);
}
