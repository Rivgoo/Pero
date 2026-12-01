using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Observability;

namespace Pero.Core.Pipeline;

public interface IMorphologyEnricher
{
    void Enrich(
        AnalyzedDocument document,
        IUserLexicon? userLexicon = null,
        CancellationToken cancellationToken = default);

    void Enrich(
        AnalyzedDocument document,
        IUserLexicon? userLexicon,
        ITelemetryCollector telemetry,
        CancellationToken cancellationToken = default) =>
        Enrich(document, userLexicon, cancellationToken);
}
