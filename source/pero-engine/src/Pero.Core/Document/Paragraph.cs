using Pero.Core.Text;

namespace Pero.Core.Document;

/// <summary>
/// Represents a structural paragraph grouping consecutive sentences separated by hard paragraph breaks.
/// </summary>
public sealed class Paragraph
{
    public Paragraph(
        int paragraphIndex,
        IReadOnlyList<Sentence> documentSentences,
        int sentenceStartIndex,
        int sentenceCount,
        IReadOnlyList<Token> documentTokens,
        int tokenStartIndex,
        int tokenCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(paragraphIndex);

        ParagraphIndex = paragraphIndex;
        SentenceStartIndex = sentenceStartIndex;
        SentenceCount = sentenceCount;
        TokenStartIndex = tokenStartIndex;
        TokenCount = tokenCount;

        Sentences = new ReadOnlyListSlice<Sentence>(documentSentences, sentenceStartIndex, sentenceCount);
        Tokens = new ReadOnlyListSlice<Token>(documentTokens, tokenStartIndex, tokenCount);
        Span = tokenCount > 0
            ? TextSpan.FromBounds(Tokens[0].Span.Start, Tokens[^1].Span.End)
            : TextSpan.Empty;
    }

    public int ParagraphIndex { get; }
    public int SentenceStartIndex { get; }
    public int SentenceCount { get; }
    public int TokenStartIndex { get; }
    public int TokenCount { get; }
    public IReadOnlyList<Sentence> Sentences { get; }
    public IReadOnlyList<Token> Tokens { get; }
    public TextSpan Span { get; }
}
