using Pero.Core.Common.Guards;
using Pero.Core.Text;

namespace Pero.Core.Document;

/// <summary>
/// Contiguous segment produced by Pre-Tokenization partitioning prose from protected non-prose entities.
/// </summary>
public sealed class TextFragment
{
    public TextFragment(
        string text,
        FragmentKind kind,
        TextSpan span,
        EntityKind entityKind = EntityKind.None)
    {
        ArgumentNullException.ThrowIfNull(text);
        Guard.DefinedEnum(kind);
        Guard.DefinedEnum(entityKind);

        Text = text;
        Kind = kind;
        Span = span;
        EntityKind = entityKind;
    }

    public string Text { get; }
    public FragmentKind Kind { get; }
    public TextSpan Span { get; }
    public EntityKind EntityKind { get; }
}
