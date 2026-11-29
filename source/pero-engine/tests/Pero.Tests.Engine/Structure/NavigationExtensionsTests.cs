using Pero.Core.Document;
using Pero.Core.Text;
using Pero.Engine.Structure;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Engine.Structure;

public sealed class NavigationExtensionsTests
{
    [Fact]
    public void DocumentAndSentenceNavigation_UsesO1IndicesAcrossBoundaries()
    {
        Token[] tokens =
        [
            new("Перше", "перше", TokenKind.Word, new TextSpan(0, 5), traits: TokenTraits.StartsUpper),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(5, 1)),
            new("слово", "слово", TokenKind.Word, new TextSpan(6, 5)),
            new(".", ".", TokenKind.Punctuation, new TextSpan(11, 1)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(12, 1)),
            new("Друге", "друге", TokenKind.Word, new TextSpan(13, 5), traits: TokenTraits.StartsUpper),
            new(",", ",", TokenKind.Punctuation, new TextSpan(18, 1))
        ];

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceTokens("Перше слово. Друге,", tokens);
        Token first = doc.Tokens[0];
        Token secondWord = doc.Tokens[2];
        Token comma = doc.Tokens[6];

        doc.GetPreviousToken(first).Should().BeNull();
        doc.GetPreviousSignificantToken(first).Should().BeNull();
        doc.GetNextToken(comma).Should().BeNull();
        doc.GetNextSignificantToken(comma).Should().BeNull();

        doc.GetPreviousToken(secondWord)!.Kind.Should().Be(TokenKind.Whitespace);
        doc.GetPreviousSignificantToken(secondWord).Should().Be(first);
        doc.GetNextToken(first)!.Kind.Should().Be(TokenKind.Whitespace);
        doc.GetNextSignificantToken(first).Should().Be(secondWord);

        Sentence s = doc.Sentences[0];
        s.GetPreviousSignificantToken(secondWord).Should().Be(first);
        s.GetNextSignificantToken(secondWord)!.Text.Should().Be(".");
        s.GetPreviousToken(first).Should().BeNull();
        s.GetNextToken(comma).Should().BeNull();
    }

    [Fact]
    public void TokenNavigationExtensions_EvaluatePredicatesAndSkipClosingQuotes()
    {
        Token[] tokens =
        [
            new("Т", "т", TokenKind.Word, new TextSpan(0, 1), traits: TokenTraits.StartsUpper),
            new(".", ".", TokenKind.Punctuation, new TextSpan(1, 1)),
            new("»", "»", TokenKind.Punctuation, new TextSpan(2, 1)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(3, 1)),
            new("42", "42", TokenKind.Number, new TextSpan(4, 2))
        ];

        var closing = new HashSet<string>(StringComparer.Ordinal) { "»", ")" };

        tokens.GetNextSignificantSkippingClosing(1, closing).Should().Be(tokens[4]);
        tokens[0].IsInitial().Should().BeTrue();
        tokens[0].IsCapitalized().Should().BeTrue();
        tokens[0].IsLowerCase().Should().BeFalse();
        tokens[4].IsNumber().Should().BeTrue();
        tokens[1].IsInternalPunctuation().Should().BeFalse();

        ((Token?)null).IsCapitalized().Should().BeFalse();
        ((Token?)null).IsNumber().Should().BeFalse();
    }
}
