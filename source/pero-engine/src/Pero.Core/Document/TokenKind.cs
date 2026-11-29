namespace Pero.Core.Document;

public enum TokenKind
{
    Unknown = 0,
    Word = 1,
    Number = 2,
    Whitespace = 3,
    NewLine = 4,
    Punctuation = 5,
    Symbol = 6,
    ProtectedEntity = 7
}
