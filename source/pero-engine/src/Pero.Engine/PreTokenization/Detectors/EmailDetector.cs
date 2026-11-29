using System.Buffers;
using System.Text.RegularExpressions;
using Pero.Core.Document;

namespace Pero.Engine.PreTokenization.Detectors;

public sealed partial class EmailDetector : RegexFragmentDetector
{
    private static readonly SearchValues<char> _triggers = SearchValues.Create("@");

    public EmailDetector()
        : base(
            priority: 90,
            entityKind: EntityKind.Email,
            regex: EmailPattern(),
            triggerChars: _triggers)
    {
    }

    [GeneratedRegex(
        @"\b[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex EmailPattern();
}
