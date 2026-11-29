using System.Buffers;
using System.Text.RegularExpressions;
using Pero.Core.Document;

namespace Pero.Engine.PreTokenization.Detectors;

public sealed partial class MarkdownFormatDetector : RegexFragmentDetector
{
    private static readonly SearchValues<char> _triggers = SearchValues.Create("*_~");

    public MarkdownFormatDetector()
        : base(
            priority: 85,
            entityKind: EntityKind.MarkdownFormat,
            regex: MarkdownPattern(),
            triggerChars: _triggers)
    {
    }

    [GeneratedRegex(
        @"(?:\*\*[^*\n\r]+\*\*|__[^_\n\r]+__|~~[^~\n\r]+~~|\*[^*\n\r]+\*|_[^_\n\r]+_)",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex MarkdownPattern();
}
