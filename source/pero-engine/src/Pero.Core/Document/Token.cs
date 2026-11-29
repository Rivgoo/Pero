using Pero.Core.Common.Guards;
using Pero.Core.Text;

namespace Pero.Core.Document;

/// <summary>
/// Immutable lexical atom within the normalized document token stream.
/// </summary>
public sealed class Token
{
    public Token(
        string text,
        string normalizedText,
        TokenKind kind,
        TextSpan span,
        int documentIndex = -1,
        int sentenceIndex = -1,
        EntityKind entityKind = EntityKind.None,
        TokenTraits traits = TokenTraits.None)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(normalizedText);
        Guard.DefinedEnum(kind);
        Guard.DefinedEnum(entityKind);

        Text = text;
        NormalizedText = normalizedText;
        Kind = kind;
        Span = span;
        DocumentIndex = documentIndex;
        SentenceIndex = sentenceIndex;
        EntityKind = entityKind;
        Traits = traits;
    }

    public string Text { get; }
    public string NormalizedText { get; }
    public TokenKind Kind { get; }
    public EntityKind EntityKind { get; }
    public TokenTraits Traits { get; }
    public TextSpan Span { get; }
    public int DocumentIndex { get; }
    public int SentenceIndex { get; }

    public bool IsWord => Kind == TokenKind.Word;
    public bool IsWhitespaceOrNewLine => Kind is TokenKind.Whitespace or TokenKind.NewLine;
    public bool IsSignificant => Kind is not TokenKind.Whitespace and not TokenKind.NewLine;

    public bool HasTrait(TokenTraits trait) => (Traits & trait) == trait;

    public Token WithIndices(int documentIndex, int sentenceIndex) =>
        new(Text, NormalizedText, Kind, Span, documentIndex, sentenceIndex, EntityKind, Traits);

    public override string ToString() => $"[{Kind}] '{Text}' {Span}";
}
