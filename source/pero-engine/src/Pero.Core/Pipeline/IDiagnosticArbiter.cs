using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;

namespace Pero.Core.Pipeline;

public sealed record ArbitrationOutcome(
    IReadOnlyList<Diagnostic> Accepted,
    IReadOnlyList<SuppressedDiagnostic> Suppressed);

public interface IDiagnosticArbiter
{
    ArbitrationOutcome Resolve(
        AnalyzedDocument document,
        IReadOnlyList<Diagnostic> rawDiagnostics,
        IReadOnlyDictionary<RuleId, RuleDescriptor> ruleCatalog,
        AnalysisProfile profile,
        bool captureSuppressed,
        Action<EngineWarning>? onWarning = null,
        CancellationToken cancellationToken = default);
}
