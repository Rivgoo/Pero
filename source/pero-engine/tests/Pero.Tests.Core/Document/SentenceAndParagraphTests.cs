using Pero.Core.Document;
using Pero.Core.Text;

namespace Pero.Tests.Core.Document;

public sealed class SentenceAndParagraphTests
{
    [Fact]
    public void SentenceAndParagraph_ExposeZeroCopySlicesSpanAndText()
    {
        Token[] allTokens =
        [
            new("Привіт", "привіт", TokenKind.Word, new TextSpan(0, 6), 0, 0),
            new(".", ".", TokenKind.Punctuation, new TextSpan(6, 1), 1, 0),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(7, 1), 2, 1),
            new("Світ", "світ", TokenKind.Word, new TextSpan(8, 4), 3, 1),
            new("!", "!", TokenKind.Punctuation, new TextSpan(12, 1), 4, 1)
        ];

        var sentences = new List<Sentence>
        {
            new(0, 0, allTokens, 0, 2),
            new(1, 0, allTokens, 2, 3)
        };

        var paragraph = new Paragraph(0, sentences, 0, 2, allTokens, 0, allTokens.Length);

        sentences[0].ToString().Should().Be("Привіт.");
        sentences[0].Span.Should().Be(TextSpan.FromBounds(0, 7));
        sentences[1].ToString().Should().Be(" Світ!");
        sentences[1].Span.Should().Be(TextSpan.FromBounds(7, 13));
        sentences[1].Tokens.Select(static t => t.Text).Should().Equal(" ", "Світ", "!");

        paragraph.Span.Should().Be(TextSpan.FromBounds(0, 13));
        paragraph.Sentences.Should().HaveCount(2);
        paragraph.Tokens.Should().HaveCount(5);

        ((Action)(() => _ = sentences[1].Tokens[-1])).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = sentences[1].Tokens[3])).Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void EmptySlices_ProduceEmptySpanAndEmptyString_AndRejectInvalidBounds()
    {
        Token[] emptyTokens = [];
        var emptySentence = new Sentence(0, 0, emptyTokens, 0, 0);
        var emptyParagraph = new Paragraph(0, [], 0, 0, emptyTokens, 0, 0);

        emptySentence.Span.Should().Be(TextSpan.Empty);
        emptySentence.ToString().Should().BeEmpty();
        emptyParagraph.Span.Should().Be(TextSpan.Empty);

        ((Action)(() => _ = new Sentence(-1, 0, emptyTokens, 0, 0))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new Sentence(0, -1, emptyTokens, 0, 0))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new Sentence(0, 0, emptyTokens, 0, 1))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new Paragraph(-1, [], 0, 0, emptyTokens, 0, 0))).Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AnalyzedDocument_InitializesDefaultOrProvidedAnnotationStore()
    {
        var source = new SourceText("abc");
        var doc = new AnalyzedDocument(source, "abc", SourceMap.Identity(3), [], [], []);
        doc.Annotations.Should().NotBeNull();

        var customStore = new AnnotationStore();
        var docWithStore = new AnalyzedDocument(source, "abc", SourceMap.Identity(3), [], [], [], customStore);
        docWithStore.Annotations.Should().BeSameAs(customStore);

        ((Action)(() => _ = new AnalyzedDocument(null!, "abc", SourceMap.Identity(3), [], [], [])))
            .Should().ThrowExactly<ArgumentNullException>();
    }
}
