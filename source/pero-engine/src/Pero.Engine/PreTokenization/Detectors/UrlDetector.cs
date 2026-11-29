using System.Text.RegularExpressions;
using Pero.Core.Document;

namespace Pero.Engine.PreTokenization.Detectors;

public sealed partial class UrlDetector : RegexFragmentDetector
{
    public UrlDetector()
        : base(
            priority: 95,
            entityKind: EntityKind.Url,
            regex: UrlPattern(),
            requiredSubstring: "http",
            substringComparison: StringComparison.OrdinalIgnoreCase)
    {
    }

    protected override int TrimMatchLength(ReadOnlySpan<char> text, int index, int length)
    {
        int end = index + length;

        while (end > index)
        {
            char last = text[end - 1];
            if (last is '.' or ',' or ';' or ':' or '!' or '?')
            {
                end--;
                continue;
            }

            if (last == ')' && HasUnmatchedClosingParen(text.Slice(index, end - index)))
            {
                end--;
                continue;
            }

            break;
        }

        return end - index;
    }

    private static bool HasUnmatchedClosingParen(ReadOnlySpan<char> urlSlice)
    {
        int open = 0;
        int close = 0;

        foreach (char c in urlSlice)
        {
            if (c == '(')
                open++;
            else if (c == ')')
                close++;
        }

        return close > open;
    }

    [GeneratedRegex(
        @"https?://(?:www\.)?[-a-zA-Z0-9@:%._+~#=]{1,256}\.[a-zA-Z0-9()]{1,6}\b(?:[-a-zA-Z0-9()@:%_+.~#?&//=]*)",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex UrlPattern();
}
