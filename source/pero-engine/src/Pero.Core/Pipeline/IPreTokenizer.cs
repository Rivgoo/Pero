using Pero.Core.Document;

namespace Pero.Core.Pipeline;

public interface IPreTokenizer
{
    IReadOnlyList<TextFragment> Scan(string normalizedText, CancellationToken cancellationToken = default);
}
