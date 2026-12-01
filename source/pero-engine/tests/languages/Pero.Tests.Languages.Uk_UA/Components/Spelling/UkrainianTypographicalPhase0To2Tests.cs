using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Components.Spelling;

[Collection(UkrainianEngineCollection.Name)]
public sealed class UkrainianTypographicalPhase0To2Tests(UkrainianEngineFixture fixture)
{
    [Theory]
    [InlineData("Шоооо це було?", "Шоооо", "Шо")]
    [InlineData("Прииивіііт, друже!", "Прииивіііт", "Привіт")]
    [InlineData("Привуууут, друже!", "Привуууут", "Привіт")]
    [InlineData("Таааакдобре вийшло!", "Таааакдобре", "Так добре")]
    [InlineData("Помилка валіадції даних.", "валіадції", "валідації")]
    [InlineData("Треба смистемватизувати дані.", "смистемватизувати", "систематизувати")]
    [InlineData("Треба систематитизувати дані.", "систематитизувати", "систематизувати")]
    [InlineData("Вивчаю програмуваннявання щодня.", "програмуваннявання", "програмування")]
    [InlineData("Дитина грає у мґяч.", "мґяч", "м'яч")]
    [InlineData("пРВИТ, як справи?", "пРВИТ", "Привіт")]
    public void Analyze_Phase0To2TypoPatterns_RecoversExactTop1FixAndConverges(
        string input,
        string expectedOriginal,
        string expectedTop1)
    {
        AnalysisReport report = fixture.Engine.Analyze(new AnalysisCommand(input, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(input, report.Diagnostics);

        Diagnostic? target = report.Diagnostics.FirstOrDefault(d =>
            string.Equals(d.OriginalText, expectedOriginal, StringComparison.Ordinal));

        target.Should().NotBeNull($"expected diagnostic on '{expectedOriginal}' in '{input}'");
        target!.RuleId.Should().Be(UkrainianRuleCatalog.SpellingErrorId);
        target.Fixes.Should().NotBeEmpty();
        target.Fixes[0].Edits[0].ReplacementText.Should().Be(expectedTop1);

        string fixedText = DiagnosticVerifier.ApplyFix(input, target.Fixes[0]);
        AnalysisReport recheck = fixture.Engine.Analyze(new AnalysisCommand(fixedText, LanguageCode.UkUa)).AssertSuccess();
        recheck.Diagnostics.Should().NotContain(d => d.RuleId == UkrainianRuleCatalog.SpellingErrorId);
    }

    [Fact]
    public void Analyze_StressMarksAndNonBreakingHyphens_ProduceZeroFalsePositives()
    {
        const string stressedAndNbhText = "Украї\u0301на — вели\u0301ка держа\u0301ва, де говорять по\u2011українськи і п'ють молоко\u0301.";
        AnalysisReport report = fixture.Engine.Analyze(new AnalysisCommand(stressedAndNbhText, LanguageCode.UkUa)).AssertSuccess();

        DiagnosticVerifier.VerifyUniversalInvariants(stressedAndNbhText, report.Diagnostics);
        report.Diagnostics.Should().BeEmpty("combining acute stress marks (U+0301) and non-breaking hyphens (U+2011) must be lookup-transparent");
    }

    [Fact]
    public void Analyze_MultiCharacterAnagramTypoglycemia_RecoversTop1WhenAnagramIndexIsEmbedded()
    {
        if (fixture.InitializationReport.Warnings.Any(static w => w.Code == "UK_ANAGRAM_MISSING"))
            return;

        const string input = "Нам потрібно стисематизувати всі зібрані дані.";
        AnalysisReport report = fixture.Engine.Analyze(new AnalysisCommand(input, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(input, report.Diagnostics);

        Diagnostic? target = report.Diagnostics.FirstOrDefault(static d => d.OriginalText == "стисематизувати");
        target.Should().NotBeNull();
        target!.Fixes.Should().NotBeEmpty();
        target.Fixes[0].Edits[0].ReplacementText.Should().Be("систематизувати");
    }
}
