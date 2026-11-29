using Pero.Core.Diagnostics;
using Pero.Core.Observability;

namespace Pero.Core.Engine;

public sealed record AnalysisReport(
    IReadOnlyList<Diagnostic> Diagnostics,
    DocumentStatistics Statistics,
    IReadOnlyList<EngineWarning> Warnings,
    TelemetrySnapshot? Telemetry = null);
