using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Components.Spelling;

[Collection(UkrainianEngineCollection.Name)]
public sealed class UkrainianTypographicalPhase3To6SyntheticTests(UkrainianEngineFixture fixture)
{
    [Fact]
    public void Analyze_MojibakeAndHtmlEntityLeaks_DecodeAndClaimBeforeSpelling()
    {
        const string mojibakeInput = "РџСЂРёРІС–С‚, світ!";
        AnalysisReport mojibakeReport = fixture.Engine.Analyze(new AnalysisCommand(mojibakeInput, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(mojibakeInput, mojibakeReport.Diagnostics);

        mojibakeReport.Diagnostics.Should().ContainSingle();
        mojibakeReport.Diagnostics[0].RuleId.Should().Be(UkrainianRuleCatalog.ArtifactMojibakeId);
        DiagnosticVerifier.ApplyFix(mojibakeInput, mojibakeReport.Diagnostics[0].Fixes[0]).Should().Be("Привіт, світ!");

        const string htmlInput = "Привіт&nbsp;світ&mdash;радість!";
        AnalysisReport htmlReport = fixture.Engine.Analyze(new AnalysisCommand(htmlInput, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(htmlInput, htmlReport.Diagnostics);
        htmlReport.Diagnostics.Should().Contain(d => d.RuleId == UkrainianRuleCatalog.ArtifactHtmlEntityId && d.OriginalText == "&nbsp;");
        htmlReport.Diagnostics.Should().Contain(d => d.RuleId == UkrainianRuleCatalog.ArtifactHtmlEntityId && d.OriginalText == "&mdash;");
    }

    [Fact]
    public void Analyze_RussianLayoutIntrusion_FixesIsolatedWordButProtectsIntentionalRussianSentence()
    {
        const string ukWithRuChar = "Моя рідна украына розквітає.";
        AnalysisReport ukReport = fixture.Engine.Analyze(new AnalysisCommand(ukWithRuChar, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(ukWithRuChar, ukReport.Diagnostics);

        Diagnostic? ruDiag = ukReport.Diagnostics.FirstOrDefault(static d => d.RuleId == UkrainianRuleCatalog.ArtifactRussianLayoutId);
        ruDiag.Should().NotBeNull();
        ruDiag!.Fixes[0].Edits[0].ReplacementText.Should().Be("україна");

        // Sentence-level Russian prose guard must prevent RU-to-UK mangling
        const string russianSentence = "Привет, как твои дела здесь сегодня вечером?";
        AnalysisReport ruSentenceReport = fixture.Engine.Analyze(new AnalysisCommand(russianSentence, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(russianSentence, ruSentenceReport.Diagnostics);
        ruSentenceReport.Diagnostics.Should().NotContain(d => d.RuleId == UkrainianRuleCatalog.ArtifactRussianLayoutId);
    }

    [Fact]
    public void Analyze_RealWordSyntacticViolations_CatchImpossibleConstructionsAndPrioritizeUmiasGrammarRules()
    {
        (string Input, string Target, string Expected, RuleId ExpectedRule)[] cases =
        [
            ("Вибач, але я на знаю відповіді.", "на", "не", UkrainianRuleCatalog.SpellingRealWordId),
            ("Він море прийти завтра.", "море", "може", UkrainianRuleCatalog.SpellingRealWordId),
            ("Він бачить мине щодня.", "мине", "мене", UkrainianRuleCatalog.SpellingRealWordId),
            ("Сьогодні новий книга лежить на столі.", "новий", "нова", UkrainianRuleCatalog.GrammarAdjNounAgreementId),
            ("Він прийшов без книга.", "книга", "книги", UkrainianRuleCatalog.GrammarPrepositionCaseId)
        ];

        foreach ((string input, string target, string expected, RuleId expectedRule) in cases)
        {
            AnalysisReport report = fixture.Engine.Analyze(new AnalysisCommand(input, LanguageCode.UkUa)).AssertSuccess();
            DiagnosticVerifier.VerifyUniversalInvariants(input, report.Diagnostics);

            Diagnostic? match = report.Diagnostics.FirstOrDefault(d =>
                d.RuleId == expectedRule &&
                string.Equals(d.OriginalText, target, StringComparison.Ordinal));

            match.Should().NotBeNull($"expected [{expectedRule}] diagnostic on '{target}' in '{input}'");
            match!.Fixes[0].Edits[0].ReplacementText.Should().Be(expected);
        }

        // When Grammar category is disabled, RW-05/RW-06 cleanly fall back to SpellingRealWordId
        var noGrammarProfile = new AnalysisProfile(disabledCategories: new HashSet<DiagnosticCategory> { DiagnosticCategory.Grammar });
        AnalysisReport fallbackReport = fixture.Engine.Analyze(
            new AnalysisCommand("Він прийшов без книга.", LanguageCode.UkUa, noGrammarProfile)).AssertSuccess();

        fallbackReport.Diagnostics.Should().Contain(d =>
            d.RuleId == UkrainianRuleCatalog.SpellingRealWordId &&
            d.OriginalText == "книга" &&
            d.Fixes[0].Edits[0].ReplacementText == "книги");

        // Valid sentences with identical words must NOT trigger RealWord or Grammar false positives
        string[] validSentences =
        [
            "Книга лежить на столі.",
            "Чорне море дуже тепле влітку.",
            "Цей день швидко мине без турбот.",
            "Новий день принесе нові можливості."
        ];

        foreach (string clean in validSentences)
        {
            AnalysisReport cleanReport = fixture.Engine.Analyze(new AnalysisCommand(clean, LanguageCode.UkUa)).AssertSuccess();
            cleanReport.Diagnostics.Should().NotContain(
                d => d.RuleId == UkrainianRuleCatalog.SpellingRealWordId || d.Category == DiagnosticCategory.Grammar,
                $"clean sentence '{clean}' must never trigger false-positive RealWord or Grammar diagnostic");
        }
    }

    [Fact]
    public void Analyze_PostSpellingTypographyAndQuotes_HandlesReversedMixedQuotesAndEllipsisWithPravopys163Guard()
    {
        const string reversed = "Він сказав »Привіт« усім.";
        AnalysisReport revReport = fixture.Engine.Analyze(new AnalysisCommand(reversed, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(reversed, revReport.Diagnostics);
        revReport.Diagnostics.Should().ContainSingle().Which.RuleId.Should().Be(UkrainianRuleCatalog.PunctReversedOrMixedQuotesId);
        DiagnosticVerifier.ApplyFix(reversed, revReport.Diagnostics[0].Fixes[0]).Should().Be("Він сказав «Привіт» усім.");

        const string mixed = "Він сказав «Привіт\".";
        AnalysisReport mixReport = fixture.Engine.Analyze(new AnalysisCommand(mixed, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(mixed, mixReport.Diagnostics);
        mixReport.Diagnostics.Should().ContainSingle().Which.RuleId.Should().Be(UkrainianRuleCatalog.PunctReversedOrMixedQuotesId);
        DiagnosticVerifier.ApplyFix(mixed, mixReport.Diagnostics[0].Fixes[0]).Should().Be("Він сказав «Привіт».");

        const string malformed = "Зачекай хвилинку....";
        AnalysisReport ellReport = fixture.Engine.Analyze(new AnalysisCommand(malformed, LanguageCode.UkUa)).AssertSuccess();
        ellReport.Diagnostics.Should().ContainSingle().Which.RuleId.Should().Be(UkrainianRuleCatalog.PunctMalformedEllipsisId);
        DiagnosticVerifier.ApplyFix(malformed, ellReport.Diagnostics[0].Fixes[0]).Should().Be("Зачекай хвилинку...");

        // Ukrainian Правопис § 163: "?!.." / "!.." / "?.." are valid 3-mark ellipses and must NOT be flagged!
        const string validPravopys = "Що ти кажеш?!.. Неймовірно!..";
        AnalysisReport validReport = fixture.Engine.Analyze(new AnalysisCommand(validPravopys, LanguageCode.UkUa)).AssertSuccess();
        validReport.Diagnostics.Should().NotContain(d => d.RuleId == UkrainianRuleCatalog.PunctMalformedEllipsisId);
    }

    [Fact]
    public void Analyze_IncrementalMegaParagraphParity_MatchesFullAnalyzeWithAllPhase3To5RulesActive()
    {
        string mega =
            "РџСЂРёРІС–С‚, друзі! Вибач, але я на знаю, де книга. " +
            string.Concat(Enumerable.Repeat("Сучасна українська мова розвивається щодня. ", 25)) +
            "Він сказав »Привіт« і пішов вм істі шукати прив,т....";

        AnalysisReport full = fixture.Engine.Analyze(new AnalysisCommand(mega, LanguageCode.UkUa)).AssertSuccess();
        IncrementalAnalysisReport inc = fixture.Engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            "phase3-6-mega-parity",
            baseVersion: 0,
            targetVersion: 1,
            mode: IncrementalSyncMode.Full,
            language: LanguageCode.UkUa,
            fullText: mega,
            timeBudgetMs: 10_000.0)).AssertSuccess();

        inc.IsComplete.Should().BeTrue();
        inc.Diagnostics.Should().HaveSameCount(full.Diagnostics);

        for (int i = 0; i < full.Diagnostics.Count; i++)
        {
            inc.Diagnostics[i].RuleId.Should().Be(full.Diagnostics[i].RuleId);
            inc.Diagnostics[i].Span.Should().Be(full.Diagnostics[i].Span);
            inc.Diagnostics[i].OriginalText.Should().Be(full.Diagnostics[i].OriginalText);
        }
    }
}
