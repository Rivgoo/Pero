using Pero.Core.Document;
using Pero.Core.Text;

namespace Pero.Core.Pipeline;

public interface IDocumentStructureBuilder
{
    AnalyzedDocument Build(
        SourceText sourceText,
        string normalizedText,
        SourceMap sourceMap,
        IReadOnlyList<Token> tokens,
        IReadOnlyList<TextFragment> fragments,
        CancellationToken cancellationToken = default);
}
