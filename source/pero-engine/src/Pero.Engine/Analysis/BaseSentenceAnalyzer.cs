using Pero.Core.Document;
using Pero.Core.Pipeline;

namespace Pero.Engine.Analysis;

public abstract class BaseSentenceAnalyzer : BaseAnalyzerComponent, ISentenceAnalyzer
{
    public void Analyze(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(collector);

        if (sentence.Tokens.Count == 0)
            return;

        context.CancellationToken.ThrowIfCancellationRequested();
        Execute(sentence, context, collector);
    }

    protected abstract void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector);
}
