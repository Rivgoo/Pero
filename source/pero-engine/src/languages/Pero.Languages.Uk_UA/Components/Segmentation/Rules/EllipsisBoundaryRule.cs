using Pero.Core.Document;
using Pero.Engine.Structure;

namespace Pero.Languages.Uk_UA.Components.Segmentation.Rules;

public sealed class EllipsisBoundaryRule : ISentenceBoundaryRule
{
    public SentenceBoundaryDecision Check(IReadOnlyList<Token> tokens, int currentIndex)
    {
        string terminator = tokens[currentIndex].Text;
        if (!terminator.Contains("..", StringComparison.Ordinal) && terminator != "…")
            return SentenceBoundaryDecision.Pass;

        var (prev, _) = tokens.GetPreviousSignificantWithIndex(currentIndex);
        Token? next = tokens.GetNextSignificant(currentIndex);

        if (next.IsLowerCase())
            return SentenceBoundaryDecision.DoNotBreak;

        return prev is null
            ? SentenceBoundaryDecision.DoNotBreak
            : SentenceBoundaryDecision.Break;
    }
}
