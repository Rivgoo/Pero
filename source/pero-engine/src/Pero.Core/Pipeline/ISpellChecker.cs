using Pero.Core.Diagnostics;
using Pero.Core.Document;

namespace Pero.Core.Pipeline;

public interface ISpellChecker
{
    IReadOnlyCollection<RuleDescriptor> SupportedRules { get; }

    void Check(AnalyzedDocument document, IAnalysisContext context, IDiagnosticCollector collector);
}
