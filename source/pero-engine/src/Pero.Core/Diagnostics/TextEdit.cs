using Pero.Core.Text;

namespace Pero.Core.Diagnostics;

/// <summary>
/// Atomic text replacement anchored to a <see cref="TextSpan"/>.
/// </summary>
public sealed record TextEdit
{
    public TextEdit(TextSpan span, string replacementText)
    {
        ArgumentNullException.ThrowIfNull(replacementText);
        Span = span;
        ReplacementText = replacementText;
    }

    public TextSpan Span { get; }
    public string ReplacementText { get; }
}
