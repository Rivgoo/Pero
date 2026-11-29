using Pero.Core.Document;

namespace Pero.Engine.Structure;

public static class TokenNavigationExtensions
{
    public static (Token? Token, int Index) GetPreviousSignificantWithIndex(this IReadOnlyList<Token> context, int index)
    {
        ArgumentNullException.ThrowIfNull(context);

        for (int i = index - 1; i >= 0; i--)
            if (context[i].IsSignificant)
                return (context[i], i);

        return (null, -1);
    }

    public static Token? GetNextSignificant(this IReadOnlyList<Token> context, int index)
    {
        ArgumentNullException.ThrowIfNull(context);

        for (int i = index + 1; i < context.Count; i++)
            if (context[i].IsSignificant)
                return context[i];

        return null;
    }

    public static Token? GetNextSignificantSkippingClosing(
        this IReadOnlyList<Token> context,
        int currentIndex,
        IReadOnlySet<string> closingPunctuation)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(closingPunctuation);

        for (int i = currentIndex + 1; i < context.Count; i++)
        {
            var token = context[i];
            if (!token.IsSignificant || closingPunctuation.Contains(token.Text))
                continue;

            return token;
        }

        return null;
    }

    public static bool IsCapitalized(this Token? token) =>
        token is not null && token.Kind == TokenKind.Word && token.HasTrait(TokenTraits.StartsUpper);

    public static bool IsLowerCase(this Token? token) =>
        token is not null && token.Kind == TokenKind.Word && token.Text.Length > 0 && char.IsLower(token.Text[0]);

    public static bool IsNumber(this Token? token) =>
        token is not null && token.Kind == TokenKind.Number;

    public static bool IsInitial(this Token? token) =>
        token is not null && token.Kind == TokenKind.Word && token.Text.Length == 1 && char.IsUpper(token.Text[0]);

    public static bool IsInternalPunctuation(this Token? token) =>
        token is not null && token.Kind == TokenKind.Punctuation && token.Text is "," or ";" or ":";
}
