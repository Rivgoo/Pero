using System.Buffers;
using System.Text.RegularExpressions;
using Pero.Core.Document;

namespace Pero.Engine.PreTokenization.Detectors;

/// <summary>
/// Shields common technical filenames and bare domain names (e.g., "document.pdf", "site.ua")
/// so punctuation analyzers do not report missing spaces after internal dots.
/// </summary>
public sealed partial class FileNameDetector : RegexFragmentDetector
{
    private static readonly SearchValues<char> _triggers = SearchValues.Create(".");

    public FileNameDetector()
        : base(
            priority: 20,
            entityKind: EntityKind.FileName,
            regex: FileNamePattern(),
            triggerChars: _triggers)
    {
    }

    protected override bool HasPatternSignal(ReadOnlySpan<char> text)
    {
        for (int i = 1; i < text.Length - 1; i++)
        {
            if (text[i] == '.' && char.IsAsciiLetterOrDigit(text[i - 1]) && char.IsAsciiLetter(text[i + 1]))
                return true;
        }

        return false;
    }

    [GeneratedRegex(
        @"\b[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}\.(?:pdf|docx?|xlsx?|pptx?|txt|csv|json|xml|ya?ml|toml|ini|conf|log|md|html?|css|scss|js|ts|tsx|jsx|cs|py|go|rs|java|cpp|h|sh|bat|ps1|exe|dll|zip|tar|gz|png|jpe?g|gif|svg|webp|mp3|mp4|ua|com|org|net|io|dev|edu|gov)\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex FileNamePattern();
}
