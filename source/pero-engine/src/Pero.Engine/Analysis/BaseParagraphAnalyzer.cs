using Pero.Core.Document;
using Pero.Core.Pipeline;

namespace Pero.Engine.Analysis;

public abstract class BaseParagraphAnalyzer : BaseAnalyzerComponent, IParagraphAnalyzer
{
    public void Analyze(Paragraph paragraph, IAnalysisContext context, IDiagnosticCollector collector)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(collector);

        if (paragraph.Tokens.Count == 0)
            return;

        context.CancellationToken.ThrowIfCancellationRequested();
        Execute(paragraph, context, collector);
    }

    protected abstract void Execute(Paragraph paragraph, IAnalysisContext context, IDiagnosticCollector collector);
}
