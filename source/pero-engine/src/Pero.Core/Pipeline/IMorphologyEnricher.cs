using Pero.Core.Document;
using Pero.Core.Lexicon;

namespace Pero.Core.Pipeline;

public interface IMorphologyEnricher
{
    void Enrich(
        AnalyzedDocument document,
        IUserLexicon? userLexicon = null,
        CancellationToken cancellationToken = default);
}
