using Pero.Core.Document;

namespace Pero.Engine.Structure;

/// <summary>
/// O(1) indexed navigation helpers replacing legacy linear <c>ReferenceEquals</c> scans.
/// </summary>
public static class DocumentNavigationExtensions
{
    public static Token? GetPreviousToken(this AnalyzedDocument document, Token current)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(current);

        int idx = current.DocumentIndex - 1;
        return (uint)idx < (uint)document.Tokens.Count ? document.Tokens[idx] : null;
    }

    public static Token? GetNextToken(this AnalyzedDocument document, Token current)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(current);

        int idx = current.DocumentIndex + 1;
        return (uint)idx < (uint)document.Tokens.Count ? document.Tokens[idx] : null;
    }

    public static Token? GetPreviousSignificantToken(this AnalyzedDocument document, Token current)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(current);

        for (int i = current.DocumentIndex - 1; i >= 0; i--)
            if (document.Tokens[i].IsSignificant)
                return document.Tokens[i];

        return null;
    }

    public static Token? GetNextSignificantToken(this AnalyzedDocument document, Token current)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(current);

        for (int i = current.DocumentIndex + 1; i < document.Tokens.Count; i++)
            if (document.Tokens[i].IsSignificant)
                return document.Tokens[i];

        return null;
    }

    public static Token? GetPreviousToken(this Sentence sentence, Token current)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(current);

        int localIndex = current.DocumentIndex - sentence.TokenStartIndex - 1;
        return (uint)localIndex < (uint)sentence.Tokens.Count ? sentence.Tokens[localIndex] : null;
    }

    public static Token? GetNextToken(this Sentence sentence, Token current)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(current);

        int localIndex = current.DocumentIndex - sentence.TokenStartIndex + 1;
        return (uint)localIndex < (uint)sentence.Tokens.Count ? sentence.Tokens[localIndex] : null;
    }

    public static Token? GetPreviousSignificantToken(this Sentence sentence, Token current)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(current);

        int localIndex = current.DocumentIndex - sentence.TokenStartIndex - 1;
        for (int i = localIndex; i >= 0; i--)
            if (sentence.Tokens[i].IsSignificant)
                return sentence.Tokens[i];

        return null;
    }

    public static Token? GetNextSignificantToken(this Sentence sentence, Token current)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(current);

        int localIndex = current.DocumentIndex - sentence.TokenStartIndex + 1;
        for (int i = localIndex; i < sentence.Tokens.Count; i++)
            if (sentence.Tokens[i].IsSignificant)
                return sentence.Tokens[i];

        return null;
    }
}
