using Pero.Core.Document;

namespace Pero.Engine.Structure.Rules;

public sealed class PunctuationBoundaryRule : ISentenceBoundaryRule
{
    public SentenceBoundaryDecision Check(IReadOnlyList<Token> tokens, int currentIndex)
    {
        var next = tokens.GetNextSignificant(currentIndex);

        if (next is null)
            return SentenceBoundaryDecision.Break;

        if (next.IsInternalPunctuation())
            return SentenceBoundaryDecision.DoNotBreak;

        return SentenceBoundaryDecision.Pass;
    }
}
