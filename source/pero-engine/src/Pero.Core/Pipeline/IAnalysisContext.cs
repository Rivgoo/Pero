using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Observability;

namespace Pero.Core.Pipeline;

/// <summary>
/// Read-only execution context exposed to analyzers and spell-checkers.
/// </summary>
public interface IAnalysisContext
{
    AnalyzedDocument Document { get; }
    AnalysisProfile Profile { get; }
    IUserLexicon? UserLexicon { get; }
    IReadOnlyDictionary<RuleId, RuleDescriptor> RuleCatalog { get; }
    ITelemetryCollector Telemetry { get; }
    IPeroLogger Logger { get; }
    CancellationToken CancellationToken { get; }
    bool IsInspectionMode { get; }

    bool ShouldAnalyzeSentence(int sentenceIndex) => true;
    bool ShouldAnalyzeParagraph(int paragraphIndex) => true;

    void AddWarning(EngineWarning warning);
    void RecordSpellCheckTrace(SpellCheckTrace trace);
}
