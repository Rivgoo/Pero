using Pero.Core.Document;

namespace Pero.Engine.Structure.Rules;

public sealed class ExclamationQuestionBoundaryRule : ISentenceBoundaryRule
{
    public SentenceBoundaryDecision Check(IReadOnlyList<Token> tokens, int currentIndex)
    {
        string terminator = tokens[currentIndex].Text;
        return terminator.Contains('!') || terminator.Contains('?')
            ? SentenceBoundaryDecision.Break
            : SentenceBoundaryDecision.Pass;
    }
}
