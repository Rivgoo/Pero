using Pero.Core.Document;

namespace Pero.Core.Pipeline;

public interface ILexer
{
    IReadOnlyList<Token> Tokenize(IReadOnlyList<TextFragment> fragments, CancellationToken cancellationToken = default);
}
