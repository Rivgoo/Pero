using Pero.Core.Document;

namespace Pero.Core.Pipeline;

public interface IParagraphAnalyzer : IAnalysisComponent
{
    void Analyze(Paragraph paragraph, IAnalysisContext context, IDiagnosticCollector collector);
}
