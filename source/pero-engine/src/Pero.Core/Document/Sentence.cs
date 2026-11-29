using System.Text;
using Pero.Core.Text;

namespace Pero.Core.Document;

/// <summary>
/// Represents an immutable sentence slice within an <see cref="AnalyzedDocument"/>.
/// </summary>
public sealed class Sentence
{
    public Sentence(
        int sentenceIndex,
        int paragraphIndex,
        IReadOnlyList<Token> documentTokens,
        int tokenStartIndex,
        int tokenCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sentenceIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(paragraphIndex);

        SentenceIndex = sentenceIndex;
        ParagraphIndex = paragraphIndex;
        TokenStartIndex = tokenStartIndex;
        TokenCount = tokenCount;
        Tokens = new ReadOnlyListSlice<Token>(documentTokens, tokenStartIndex, tokenCount);
        Span = tokenCount > 0
            ? TextSpan.FromBounds(Tokens[0].Span.Start, Tokens[^1].Span.End)
            : TextSpan.Empty;
    }

    public int SentenceIndex { get; }
    public int ParagraphIndex { get; }
    public int TokenStartIndex { get; }
    public int TokenCount { get; }
    public IReadOnlyList<Token> Tokens { get; }
    public TextSpan Span { get; }

    public override string ToString()
    {
        if (Tokens.Count == 0)
            return string.Empty;

        var builder = new StringBuilder();
        for (int i = 0; i < Tokens.Count; i++)
            builder.Append(Tokens[i].Text);

        return builder.ToString();
    }
}
