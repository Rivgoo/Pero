using Pero.Core.Document;
using Pero.Engine.Structure;

namespace Pero.Languages.Uk_UA.Components.Segmentation.Rules;

public sealed class EllipsisBoundaryRule : ISentenceBoundaryRule
{
    public SentenceBoundaryDecision Check(IReadOnlyList<Token> tokens, int currentIndex)
    {
        Token token = tokens[currentIndex];
        string terminator = token.Text;
        if (!terminator.Contains("..", StringComparison.Ordinal) && terminator != "…")
            return SentenceBoundaryDecision.Pass;

        // Glued single-char ellipsis '…' (U+2026 = CP1251 byte 0x85 for UTF-8 'х' in mojibake) is never a sentence break
        if (terminator == "…" &&
            token.HasTrait(TokenTraits.AdjacentToPrevious) &&
            token.HasTrait(TokenTraits.AdjacentToNext))
        {
            return SentenceBoundaryDecision.DoNotBreak;
        }

        var (prev, _) = tokens.GetPreviousSignificantWithIndex(currentIndex);
        Token? next = tokens.GetNextSignificant(currentIndex);

        if (next.IsLowerCase())
            return SentenceBoundaryDecision.DoNotBreak;

        return prev is null
            ? SentenceBoundaryDecision.DoNotBreak
            : SentenceBoundaryDecision.Break;
    }
}
