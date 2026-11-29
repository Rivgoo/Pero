using System.Buffers;
using System.Text.RegularExpressions;
using Pero.Core.Document;

namespace Pero.Engine.PreTokenization.Detectors;

public sealed partial class FilePathDetector : RegexFragmentDetector
{
    private static readonly SearchValues<char> _triggers = SearchValues.Create(@"\/");

    public FilePathDetector()
        : base(
            priority: 70,
            entityKind: EntityKind.FilePath,
            regex: FilePathPattern(),
            triggerChars: _triggers)
    {
    }

    protected override bool ShouldAcceptMatch(ReadOnlySpan<char> text, int index, int length)
    {
        if (text[index] != '/')
            return true;

        if (index == 0)
            return true;

        char before = text[index - 1];
        return char.IsWhiteSpace(before) || before is '(' or '[' or '{' or '"' or '\'' or '«' or ',' or ':' or '=';
    }

    [GeneratedRegex(
        @"(?:[a-zA-Z]:\\[a-zA-Z0-9_\-.\\]*[a-zA-Z0-9_\-\\]|/[a-zA-Z0-9_\-/.]*[a-zA-Z0-9_\-/])",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex FilePathPattern();
}
