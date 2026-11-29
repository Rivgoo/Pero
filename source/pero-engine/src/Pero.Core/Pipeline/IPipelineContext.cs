using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Text;

namespace Pero.Core.Pipeline;

/// <summary>
/// Stage-level mutable pipeline execution context allowing custom language stages to transform intermediate representations.
/// </summary>
public interface IPipelineContext : IAnalysisContext
{
    SourceText SourceText { get; }
    string NormalizedText { get; set; }
    SourceMap SourceMap { get; set; }
    IReadOnlyList<TextFragment> Fragments { get; set; }
    IReadOnlyList<Token> Tokens { get; set; }
    AnalyzedDocument? NullableDocument { get; set; }
    IDiagnosticCollector Collector { get; }
    IReadOnlyList<Diagnostic> RawDiagnostics { get; }
    IReadOnlyList<Diagnostic> FinalDiagnostics { get; set; }
    IReadOnlyList<SuppressedDiagnostic> SuppressedDiagnostics { get; set; }
    IReadOnlyList<SpellCheckTrace> SpellCheckTraces { get; }
    IReadOnlyList<EngineWarning> Warnings { get; }
}
