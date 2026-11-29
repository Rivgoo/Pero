using Pero.Core.Document;
using Pero.Core.Pipeline;

namespace Pero.Engine.Analysis;

public abstract class BaseDocumentAnalyzer : BaseAnalyzerComponent, IDocumentAnalyzer
{
    public void Analyze(AnalyzedDocument document, IAnalysisContext context, IDiagnosticCollector collector)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(collector);

        if (document.Tokens.Count == 0)
            return;

        context.CancellationToken.ThrowIfCancellationRequested();
        Execute(document, context, collector);
    }

    protected abstract void Execute(AnalyzedDocument document, IAnalysisContext context, IDiagnosticCollector collector);
}
