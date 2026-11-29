using Pero.Core.Document;
using Pero.Core.Text;
using Pero.Engine.Lexing;

namespace Pero.Tests.Engine.Lexing;

public sealed class LexiconCompoundResolverTests
{
    private readonly FiniteStateLexer _lexer = new();
    private readonly LexiconCompoundResolver _resolver = new();

    [Fact]
    public void Resolve_MergesKnownTwoAndThreePartCompoundsWithGreedyMaximalMunch()
    {
        const string text = "по-українськи, віч-на-віч і км/год!";
        IReadOnlyList<Token> tokens = _lexer.Tokenize([new TextFragment(text, FragmentKind.Prose, new TextSpan(0, text.Length))]);

        var known = new HashSet<string>(StringComparer.Ordinal)
        {
            "по-українськи",
            "віч-на",
            "віч-на-віч",
            "км/год"
        };

        IReadOnlyList<Token> resolved = _resolver.Resolve(text, tokens, span => known.Contains(span.ToString()));

        List<Token> words = resolved.Where(static t => t.Kind == TokenKind.Word).ToList();
        words.Select(static w => w.Text).Should().Equal("по-українськи", "віч-на-віч", "і", "км/год");

        words[0].HasTrait(TokenTraits.ContainsHyphen).Should().BeTrue();
        words[0].HasTrait(TokenTraits.AdjacentToNext).Should().BeTrue();
        words[1].Text.Should().Be("віч-на-віч");
        words[1].Span.Should().Be(new TextSpan(text.IndexOf("віч-на-віч", StringComparison.Ordinal), 10));
        words[3].HasTrait(TokenTraits.AdjacentToNext).Should().BeTrue();
    }

    [Fact]
    public void Resolve_LeavesSpacedOrUnknownOrOversizedCompoundsSeparate()
    {
        // 125 + 1 + 5 = 131 chars > MaxCandidateChars (128)
        string oversizedLeft = new('а', 125);
        string text = $"по - українськи і невідоме-слово і {oversizedLeft}-слово";
        IReadOnlyList<Token> tokens = _lexer.Tokenize([new TextFragment(text, FragmentKind.Prose, new TextSpan(0, text.Length))]);

        IReadOnlyList<Token> resolved = _resolver.Resolve(
            text,
            tokens,
            span => !span.SequenceEqual("невідоме-слово".AsSpan()));

        resolved.Should().NotContain(t => t.Text == "по - українськи");
        resolved.Should().NotContain(t => t.Text == "невідоме-слово");
        resolved.Should().NotContain(t => t.Text.Contains(oversizedLeft) && t.Text.Contains('-'));
    }
}
