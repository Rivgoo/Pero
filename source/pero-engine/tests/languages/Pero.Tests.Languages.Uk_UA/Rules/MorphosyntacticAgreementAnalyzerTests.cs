using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Data.Golden;
using Pero.Testing.Shared.Harnesses;
using Pero.Testing.Shared.Loaders;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Rules;

[Collection(UkrainianEngineCollection.Name)]
public sealed class MorphosyntacticAgreementAnalyzerTests(UkrainianEngineFixture fixture)
    : EngineGoldenTestBase(fixture.Engine, LanguageCode.UkUa)
{
    public static TheoryData<GoldenTestCase, string> GoldenCases
    {
        get
        {
            GoldenTestSuite suite = JsonLoader.LoadSingle<GoldenTestSuite>(
                "TestCases/uk-UA/Rules/Grammar/MorphosyntacticAgreementTests.json");
            var data = new TheoryData<GoldenTestCase, string>();
            foreach (GoldenTestCase testCase in suite.Cases)
                data.Add(testCase, "MorphosyntacticAgreementTests.json");

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(GoldenCases))]
    public void Analyze_MorphosyntacticAgreementGoldenSuite_DetectsRepairsAndConverges(
        GoldenTestCase testCase,
        string fileName) =>
        AssertGolden(targetRuleId: null, testCase, fileName);

    [Theory]
    [InlineData("Він прийшов без книга.", "книга", "книги", "UK_UA_GRAMMAR_PREPOSITION_CASE")]
    [InlineData("Ми живемо у великому місто.", "місто", "місті", "UK_UA_GRAMMAR_PREPOSITION_CASE")]
    [InlineData("Сьогодні новий книга лежить на столі.", "новий", "нова", "UK_UA_GRAMMAR_ADJ_NOUN_AGREEMENT")]
    [InlineData("Я бачу новий друга.", "новий", "нового", "UK_UA_GRAMMAR_ADJ_NOUN_AGREEMENT")]
    [InlineData("На полиці стоять п'ять книга.", "книга", "книг", "UK_UA_GRAMMAR_NUMERAL_AGREEMENT")]
    [InlineData("На столі лежать три будинок.", "будинок", "будинки", "UK_UA_GRAMMAR_NUMERAL_AGREEMENT")]
    [InlineData("Студенти читає нову книгу.", "читає", "читають", "UK_UA_GRAMMAR_SUBJECT_VERB_AGREEMENT")]
    [InlineData("Нам треба читаю цю статтю.", "читаю", "читати", "UK_UA_GRAMMAR_INFINITIVE_GOVERNMENT")]
    public void Analyze_CoreAgreementErrors_DetectRepairAndConvergeCleanly(
        string input,
        string culpritWord,
        string expectedTopFix,
        string expectedRuleId)
    {
        AnalysisReport report = fixture.Engine.Analyze(new AnalysisCommand(input, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(input, report.Diagnostics);

        Diagnostic? match = report.Diagnostics.FirstOrDefault(d =>
            d.RuleId.Value == expectedRuleId &&
            string.Equals(d.OriginalText, culpritWord, StringComparison.Ordinal));

        match.Should().NotBeNull($"expected [{expectedRuleId}] on '{culpritWord}' in '{input}'");
        match!.Fixes.Should().NotBeEmpty();
        match.Fixes[0].Edits[0].ReplacementText.Should().Be(expectedTopFix);

        string fixedText = DiagnosticVerifier.ApplyFix(input, match.Fixes[0]);
        AnalysisReport recheck = fixture.Engine.Analyze(new AnalysisCommand(fixedText, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(fixedText, recheck.Diagnostics);
        recheck.Diagnostics.Should().NotContain(d => d.RuleId.Value == expectedRuleId);
    }

    [Theory]
    [InlineData("Переважна більшість поправок, внесених народними депутатами для вдосконалення прийнятого в першому читанні законопроекту, врахована.")]
    [InlineData("Загроза є велика зриву проведення весняно-польових робіт.")]
    [InlineData("І, безумовно, сільська школа потребує високопрофесійного вчителя, не переобтяженого матеріальними проблемами.")]
    [InlineData("З давніх часів у культурах усіх народів мистецтво лікування розглядали в моральному та релігійному аспектах.")]
    [InlineData("Ви\u0301корінюють борщівник хімічним та механічним способами.")]
    [InlineData("Сад має яскраво виражену основну вісь композиції — розташування елементів і конструкцій підкорене чіткій геометрії й симетрії.")]
    [InlineData("Це кімната, у якій студент читає цікаву книгу.")]
    [InlineData("Закон, про який депутат говорив учора, вже ухвалили.")]
    [InlineData("Треба було ретельно перевірити кожен документ.")]
    [InlineData("Можна буде обговорити ці пропозиції завтра.")]
    [InlineData("Може прийде завтра ввечері.")]
    [InlineData("Воли пасе досвідчений пастух.")]
    [InlineData("Закон приймають народні депутати сьогодні.")]
    public void Analyze_CleanRealWorldSyntacticConstructions_ProduceZeroGrammarFalsePositives(string cleanSentence)
    {
        AnalysisReport report = fixture.Engine.Analyze(new AnalysisCommand(cleanSentence, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(cleanSentence, report.Diagnostics);

        report.Diagnostics.Should().NotContain(
            d => d.Category == DiagnosticCategory.Grammar,
            $"clean Ukrainian sentence '{cleanSentence}' must produce zero Grammar false positives");
    }

    [Theory]
    [InlineData("Ми живемо у великому містті.", "містті", "місті")]
    [InlineData("У цьому випадк немає помилки.", "випадк", "випадку")]
    [InlineData("Він написав у своїму листі.", "своїму", "своєму")]
    [InlineData("Він прийшов без цікавої кнги.", "кнги", "книги")]
    [InlineData("На полиці лежать п'ять нових кнг.", "кнг", "книг")]
    [InlineData("Студент читв цікаву книгу.", "читв", "читав")]
    [InlineData("Нам треба прочитти цю статтю.", "прочитти", "прочитати")]
    public void Analyze_ConstrainedObliqueTypos_RanksContextuallyInflectedFormAtTop1(
        string input,
        string typoWord,
        string expectedInflectedTop1)
    {
        AnalysisReport report = fixture.Engine.Analyze(new AnalysisCommand(input, LanguageCode.UkUa)).AssertSuccess();
        DiagnosticVerifier.VerifyUniversalInvariants(input, report.Diagnostics);

        Diagnostic? match = report.Diagnostics.FirstOrDefault(d =>
            d.RuleId == UkrainianRuleCatalog.SpellingErrorId &&
            string.Equals(d.OriginalText, typoWord, StringComparison.Ordinal));

        match.Should().NotBeNull($"expected spelling error on '{typoWord}' in '{input}'");
        match!.Fixes.Should().NotBeEmpty();
        match.Fixes[0].Edits[0].ReplacementText.Should().Be(
            expectedInflectedTop1,
            $"morphosyntactic context in '{input}' must rank '{expectedInflectedTop1}' at Top-1");

        string fixedText = DiagnosticVerifier.ApplyFix(input, match.Fixes[0]);
        AnalysisReport recheck = fixture.Engine.Analyze(new AnalysisCommand(fixedText, LanguageCode.UkUa)).AssertSuccess();
        recheck.Diagnostics.Should().BeEmpty($"applying Top-1 inflected fix '{expectedInflectedTop1}' must yield clean Ukrainian text");
    }

    [Fact]
    public void Analyze_WithTelemetryEnabled_RecordsChunkingAc3AndAgreementAnalyzerMetrics()
    {
        AnalysisReport report = fixture.Engine.Analyze(
            new AnalysisCommand("Він прийшов без книга.", LanguageCode.UkUa, collectTelemetry: true)).AssertSuccess();

        report.Telemetry.Should().NotBeNull();
        report.Telemetry!.TimingsMs.Should().ContainKey("Morphology.Chunking");
        report.Telemetry.TimingsMs.Should().ContainKey("Morphology.Ac3Disambiguation");
        report.Telemetry.TimingsMs.Should().ContainKey("Analyzer.MorphosyntacticAgreement");
    }

    [Fact]
    public void Analyze_IncrementalMegaParagraphParity_MatchesFullAnalyzeWithUmiasGrammarErrors()
    {
        string mega =
            "Він прийшов без книга. " +
            string.Concat(Enumerable.Repeat("Сучасна українська літературна мова розвивається щодня. ", 22)) +
            "Ми живемо у великому місто. Студенти читає нову книгу. Нам треба читаю статтю.";

        AnalysisReport full = fixture.Engine.Analyze(new AnalysisCommand(mega, LanguageCode.UkUa)).AssertSuccess();
        IncrementalAnalysisReport inc = fixture.Engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            "umias-mega-parity",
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
            inc.Diagnostics[i].Fixes[0].Edits[0].ReplacementText.Should().Be(full.Diagnostics[i].Fixes[0].Edits[0].ReplacementText);
        }
    }
}
