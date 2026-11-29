using System.Globalization;
using System.Text;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Lexing;
using Pero.Testing.Shared.Data.Tokenization;
using Pero.Testing.Shared.Harnesses;
using Pero.Testing.Shared.Loaders;

namespace Pero.Tests.Engine.Lexing;

public sealed class FiniteStateLexerTests : LexerTestBase
{
    public static TheoryData<TokenizerTestCase, string> LexerCases
    {
        get
        {
            TokenizerTestSuite suite = JsonLoader.LoadSingle<TokenizerTestSuite>("TestCases/Lexing/FiniteStateLexerTests.json");
            var data = new TheoryData<TokenizerTestCase, string>();
            foreach (TokenizerTestCase testCase in suite.Cases)
                data.Add(testCase, "FiniteStateLexerTests.json");

            return data;
        }
    }

    protected override ILexer CreateLexer() => new FiniteStateLexer();

    [Theory]
    [MemberData(nameof(LexerCases))]
    public void Tokenize_FiniteStateSuite_ProducesExactTokensAndTraits(TokenizerTestCase testCase, string fileName) =>
        VerifyLexing(testCase, fileName);

    [Fact]
    public void Tokenize_ProtectedEntityFragment_PreservesEntityKindAndSpanWithoutSplitting()
    {
        var lexer = new FiniteStateLexer();
        var fragments = new[]
        {
            new TextFragment("Див. ", FragmentKind.Prose, new TextSpan(0, 5)),
            new TextFragment("https://pero.ua/docs", FragmentKind.ProtectedEntity, new TextSpan(5, 20), EntityKind.Url)
        };

        IReadOnlyList<Token> tokens = lexer.Tokenize(fragments);

        tokens.Should().HaveCount(4);
        tokens[0].Kind.Should().Be(TokenKind.Word);
        tokens[1].Kind.Should().Be(TokenKind.Punctuation);
        tokens[2].Kind.Should().Be(TokenKind.Whitespace);
        tokens[3].Kind.Should().Be(TokenKind.ProtectedEntity);
        tokens[3].EntityKind.Should().Be(EntityKind.Url);
        tokens[3].Text.Should().Be("https://pero.ua/docs");
        tokens[3].Span.Should().Be(new TextSpan(5, 20));
    }

    [Fact]
    public void Tokenize_CustomInternalCharacterPredicateAndNormalizationCulture_AreRespected()
    {
        var options = new LexerOptions
        {
            NormalizationCulture = new CultureInfo("tr-TR"),
            IsInternalWordCharacter = static (_, _, rune) => rune == new Rune('\'')
        };

        var lexer = new FiniteStateLexer(options);
        var fragment = new TextFragment("I'm", FragmentKind.Prose, new TextSpan(0, 3));

        IReadOnlyList<Token> tokens = lexer.Tokenize([fragment]);

        tokens.Should().ContainSingle();
        tokens[0].Kind.Should().Be(TokenKind.Word);
        tokens[0].Text.Should().Be("I'm");
        tokens[0].NormalizedText.Should().Be("ı'm");
        tokens[0].HasTrait(TokenTraits.ContainsApostrophe).Should().BeTrue();
    }
}
