using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Text;
using Pero.Engine.Data.Ngrams;
using Pero.Languages.Uk_UA.Components.Punctuation;

namespace Pero.Tests.Languages.Uk_UA.Components.Punctuation;

public sealed class UkPunctuationContextScorerTests
{
    [Fact]
    public void EvaluateAmbiguousParenthetical_WhenMozheFollowedByInfinitive_ReturnsForbidCommas()
    {
        // Arrange
        var scorer = new UkPunctuationContextScorer(NgramLanguageModel.Empty(LanguageCode.UkUa));
        Token[] tokens =
        [
            new Token("Він", "він", TokenKind.Word, new TextSpan(0, 3), 0),
            new Token(" ", " ", TokenKind.Whitespace, new TextSpan(3, 1), 1),
            new Token("може", "може", TokenKind.Word, new TextSpan(4, 4), 2),
            new Token(" ", " ", TokenKind.Whitespace, new TextSpan(8, 1), 3),
            new Token("прийти", "прийти", TokenKind.Word, new TextSpan(9, 6), 4)
        ];
        var sentence = new Sentence(0, 0, tokens, 0, tokens.Length);
        var flags = new PunctuationTokenFlags[tokens.Length];
        flags[2] = PunctuationTokenFlags.IsParentheticalAmbiguous;
        flags[4] = PunctuationTokenFlags.IsInfinitive;

        var topology = new UkClauseTopologyLayer(flags, new TokenDelimiterContext[tokens.Length], [null], [[]]);

        // Act
        ParentheticalDecision decision = scorer.EvaluateAmbiguousParenthetical(sentence, 2, topology);

        // Assert
        decision.Should().Be(ParentheticalDecision.ForbidCommas);
    }

    [Fact]
    public void EvaluateAmbiguousParenthetical_WhenOdnakAtSentenceStart_ReturnsForbidCommas()
    {
        // Arrange
        var scorer = new UkPunctuationContextScorer(NgramLanguageModel.Empty(LanguageCode.UkUa));
        Token[] tokens =
        [
            new Token("Однак", "однак", TokenKind.Word, new TextSpan(0, 5), 0),
            new Token(" ", " ", TokenKind.Whitespace, new TextSpan(5, 1), 1),
            new Token("він", "він", TokenKind.Word, new TextSpan(6, 3), 2)
        ];
        var sentence = new Sentence(0, 0, tokens, 0, tokens.Length);
        var flags = new PunctuationTokenFlags[tokens.Length];
        flags[0] = PunctuationTokenFlags.IsParentheticalAmbiguous | PunctuationTokenFlags.IsCoordinatingAdversative;

        var topology = new UkClauseTopologyLayer(flags, new TokenDelimiterContext[tokens.Length], [null], [[]]);

        // Act
        ParentheticalDecision decision = scorer.EvaluateAmbiguousParenthetical(sentence, 0, topology);

        // Assert
        decision.Should().Be(ParentheticalDecision.ForbidCommas);
    }

    [Fact]
    public void EvaluateAmbiguousParenthetical_WhenOdnakMidClause_ReturnsRequireCommas()
    {
        // Arrange
        var scorer = new UkPunctuationContextScorer(NgramLanguageModel.Empty(LanguageCode.UkUa));
        Token[] tokens =
        [
            new Token("Він", "він", TokenKind.Word, new TextSpan(0, 3), 0),
            new Token(" ", " ", TokenKind.Whitespace, new TextSpan(3, 1), 1),
            new Token("однак", "однак", TokenKind.Word, new TextSpan(4, 5), 2),
            new Token(" ", " ", TokenKind.Whitespace, new TextSpan(9, 1), 3),
            new Token("прийшов", "прийшов", TokenKind.Word, new TextSpan(10, 7), 4)
        ];
        var sentence = new Sentence(0, 0, tokens, 0, tokens.Length);
        var flags = new PunctuationTokenFlags[tokens.Length];
        flags[2] = PunctuationTokenFlags.IsParentheticalAmbiguous;

        var topology = new UkClauseTopologyLayer(flags, new TokenDelimiterContext[tokens.Length], [null], [[]]);

        // Act
        ParentheticalDecision decision = scorer.EvaluateAmbiguousParenthetical(sentence, 2, topology);

        // Assert
        decision.Should().Be(ParentheticalDecision.RequireCommas);
    }
}
