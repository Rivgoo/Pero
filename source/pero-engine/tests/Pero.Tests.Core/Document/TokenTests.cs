using Pero.Core.Document;
using Pero.Core.Text;

namespace Pero.Tests.Core.Document;

public sealed class TokenTests
{
    [Fact]
    public void Token_FlagsTraitsAndWithIndices_PreserveImmutability()
    {
        var word = new Token(
            "М'яч",
            "м'яч",
            TokenKind.Word,
            new TextSpan(0, 4),
            documentIndex: -1,
            sentenceIndex: -1,
            traits: TokenTraits.StartsUpper | TokenTraits.ContainsCyrillic | TokenTraits.ContainsApostrophe);

        word.IsWord.Should().BeTrue();
        word.IsWhitespaceOrNewLine.Should().BeFalse();
        word.IsSignificant.Should().BeTrue();
        word.HasTrait(TokenTraits.StartsUpper | TokenTraits.ContainsApostrophe).Should().BeTrue();
        word.HasTrait(TokenTraits.AllUpper).Should().BeFalse();

        Token indexed = word.WithIndices(7, 2);
        indexed.DocumentIndex.Should().Be(7);
        indexed.SentenceIndex.Should().Be(2);
        indexed.Traits.Should().Be(word.Traits);
        word.DocumentIndex.Should().Be(-1);

        var ws = new Token(" ", " ", TokenKind.Whitespace, new TextSpan(4, 1));
        var nl = new Token("\n", "\n", TokenKind.NewLine, new TextSpan(5, 1));
        ws.IsWhitespaceOrNewLine.Should().BeTrue();
        ws.IsSignificant.Should().BeFalse();
        nl.IsWhitespaceOrNewLine.Should().BeTrue();
        nl.IsSignificant.Should().BeFalse();
    }

    [Fact]
    public void TokenAndTextFragment_EnforceNullAndEnumGuards()
    {
        ((Action)(() => _ = new Token(null!, "a", TokenKind.Word, TextSpan.Empty)))
            .Should().ThrowExactly<ArgumentNullException>();
        ((Action)(() => _ = new Token("a", null!, TokenKind.Word, TextSpan.Empty)))
            .Should().ThrowExactly<ArgumentNullException>();
        ((Action)(() => _ = new Token("a", "a", (TokenKind)99, TextSpan.Empty)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new Token("a", "a", TokenKind.ProtectedEntity, TextSpan.Empty, entityKind: (EntityKind)99)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();

        var fragment = new TextFragment("https://pero.ua", FragmentKind.ProtectedEntity, new TextSpan(0, 15), EntityKind.Url);
        fragment.Kind.Should().Be(FragmentKind.ProtectedEntity);
        fragment.EntityKind.Should().Be(EntityKind.Url);

        ((Action)(() => _ = new TextFragment("x", (FragmentKind)99, TextSpan.Empty)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
    }
}
