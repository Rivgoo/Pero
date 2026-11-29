using Pero.Core.Document;

namespace Pero.Engine.Structure;

public interface ISentenceBoundaryRule
{
    SentenceBoundaryDecision Check(IReadOnlyList<Token> tokens, int currentIndex);
}
