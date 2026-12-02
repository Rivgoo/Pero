using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Testing.Shared.Assertions;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Rules.Punctuation;

[Collection(UkrainianEngineCollection.Name)]
public sealed class UkrainianPunctuationAnalyzersTests(UkrainianEngineFixture fixture)
{
    [Theory]
    [InlineData("Він хотів прийти але не встиг.", "Він хотів прийти, але не встиг.", "UK_UA_PUNCT_COMMA_BEFORE_ADVERSATIVE")]
    [InlineData("Я знаю що ти прийдеш завтра.", "Я знаю, що ти прийдеш завтра.", "UK_UA_PUNCT_COMMA_BEFORE_SUBORDINATE")]
    [InlineData("Він пішов додому тому що було пізно.", "Він пішов додому, тому що було пізно.", "UK_UA_PUNCT_COMPOUND_SUBORDINATOR_COMMA")]
    [InlineData("Він пішов додому, тому, що було пізно.", "Він пішов додому, тому що було пізно.", "UK_UA_PUNCT_COMPOUND_SUBORDINATOR_COMMA")]
    [InlineData("Це, на жаль неможливо зробити.", "Це, на жаль, неможливо зробити.", "UK_UA_PUNCT_PARENTHETICAL_COMMA")]
    [InlineData("Він навіть, не подивився на мене.", "Він навіть не подивився на мене.", "UK_UA_PUNCT_FALSE_PARENTHETICAL_COMMA")]
    [InlineData("Він, а, втім, погодився.", "Він, а втім, погодився.", "UK_UA_PUNCT_FUSED_PARENTHETICAL_COMMA")]
    [InlineData("Він читав книгу «Кобзар.»", "Він читав книгу «Кобзар».", "UK_UA_PUNCT_QUOTE_TERMINAL_PLACEMENT")]
    [InlineData("Він запитав: «Питання?»?", "Він запитав: «Питання?»", "UK_UA_PUNCT_QUOTE_TERMINAL_PLACEMENT")]
    [InlineData("Це речення (приклад,).", "Це речення (приклад),.", "UK_UA_PUNCT_PAREN_TERMINAL_AND_MARK_PLACEMENT")]
    [InlineData("Купили 5 кг. яблук.", "Купили 5 кг яблук.", "UK_UA_PUNCT_ABBREVIATION_DOT")]
    [InlineData("Ціна становить 50 коп за штуку.", "Ціна становить 50 коп. за штуку.", "UK_UA_PUNCT_ABBREVIATION_DOT")]
    [InlineData("Як це сталося?...", "Як це сталося?..", "UK_UA_PUNCT_ELLIPSIS_COMBINATION")]
    public void Analyze_UpasRules_DetectFixAndConvergeCleanly(
        string input,
        string expectedFixed,
        string expectedRuleId)
    {
        // Arrange
        var command = new AnalysisCommand(input, LanguageCode.UkUa);

        // Act
        AnalysisReport report = fixture.Engine.Analyze(command).AssertSuccess();

        // Assert
        DiagnosticVerifier.VerifyUniversalInvariants(input, report.Diagnostics);
        Diagnostic? match = report.Diagnostics.FirstOrDefault(d => d.RuleId.Value == expectedRuleId);
        match.Should().NotBeNull($"expected [{expectedRuleId}] in '{input}'");

        string afterFix = DiagnosticVerifier.ApplyFix(input, match!.Fixes[0]);
        afterFix.Should().Be(expectedFixed);

        AnalysisReport recheck = fixture.Engine.Analyze(new AnalysisCommand(afterFix, LanguageCode.UkUa)).AssertSuccess();
        recheck.Diagnostics.Should().NotContain(d => d.RuleId.Value == expectedRuleId);
    }

    [Theory]
    [InlineData("Він може прийти завтра ввечері.")]
    [InlineData("Вона сиділа замислившись.")]
    [InlineData("Він працював не покладаючи рук.")]
    [InlineData("Голодний як вовк він повернувся додому.")]
    [InlineData("Мене цікавить не як це сталося, а чому.")]
    [InlineData("Ціна становить 150 грн за кілограм.")]
    [InlineData("Вага становить 5 кг.")]
    [InlineData("Перелік вимог:\n1) перша вимога;\n2) друга вимога.")]
    public void Analyze_PravopysExceptionGuards_ProduceZeroPunctuationFalsePositives(string cleanSentence)
    {
        // Arrange
        var command = new AnalysisCommand(cleanSentence, LanguageCode.UkUa);

        // Act
        AnalysisReport report = fixture.Engine.Analyze(command).AssertSuccess();

        // Assert
        DiagnosticVerifier.VerifyUniversalInvariants(cleanSentence, report.Diagnostics);
        report.Diagnostics.Should().NotContain(
            d => d.Category == DiagnosticCategory.Punctuation || d.RuleId.Value == "UK_UA_STRUCTURAL_UNMATCHED_CLOSE",
            $"normative exception '{cleanSentence}' must not trigger any punctuation false positive");
    }
}
