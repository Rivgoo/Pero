using Pero.Testing.Shared.Loaders;
using Pero.Tests.Languages.Uk_UA.Fixtures;
using Xunit.Abstractions;

namespace Pero.Tests.Languages.Uk_UA.Benchmarks;

[Collection(UkrainianEngineCollection.Name)]
public sealed class UkrainianTypoBenchmarkTests(UkrainianEngineFixture fixture, ITestOutputHelper output)
{
    private const string MasterBenchmarkRelativePath = "TestCases/uk-UA/Benchmarks/uk_UA_typo_benchmark_v1.json";
    private const string NegativeImmunityRelativePath = "TestCases/uk-UA/Benchmarks/uk_UA_negative_immunity_v1.json";

    [Fact]
    public void SyntheticMultiDomainBenchmark_CoversAll13DomainsAndExceeds90PercentTop1Gate()
    {
        var evaluator = new TypoBenchmarkEvaluator(fixture.Engine);
        List<TypoBenchmarkCase> syntheticCases = BuildSynthetic13DomainBenchmarkCases();

        TypoBenchmarkReport report = evaluator.Evaluate("SYNTHETIC 13-DOMAIN TYPOGRAPHICAL BENCHMARK", syntheticCases);
        output.WriteLine(report.FormattedReport);

        report.Top1Accuracy.Should().BeGreaterThanOrEqualTo(0.90, report.FormattedReport);
        report.Top3Accuracy.Should().BeGreaterThanOrEqualTo(0.97, report.FormattedReport);
        report.MeanReciprocalRank.Should().BeGreaterThanOrEqualTo(0.93, report.FormattedReport);
        report.AbstentionAccuracy.Should().BeGreaterThanOrEqualTo(0.95, report.FormattedReport);
        report.ConvergenceRate.Should().BeGreaterThanOrEqualTo(0.98, report.FormattedReport);
    }

    [Fact]
    public void SyntheticNegativeImmunitySuite_MaintainsZeroPointThreePercentMaxFpr()
    {
        var evaluator = new TypoBenchmarkEvaluator(fixture.Engine);
        List<NegativeImmunityCase> negativeCases = BuildSyntheticNegativeImmunityCases();

        NegativeImmunityReport report = evaluator.EvaluateNegativeImmunity("SYNTHETIC NEGATIVE IMMUNITY SUITE", negativeCases);
        output.WriteLine(report.FormattedReport);

        report.FalsePositiveRate.Should().BeLessThanOrEqualTo(0.003, report.FormattedReport);
    }

    [Fact]
    public void ExternalMasterBenchmarkJson_WhenPresent_PassesAllQualityGates()
    {
        string? resolvedPath = TryResolveOptionalBenchmarkFile(MasterBenchmarkRelativePath);
        if (resolvedPath is null)
        {
            output.WriteLine($"Optional user-generated benchmark '{MasterBenchmarkRelativePath}' not present yet; skipping external JSON gate.");
            return;
        }

        TypoBenchmarkSuite suite = JsonLoader.LoadSingle<TypoBenchmarkSuite>(MasterBenchmarkRelativePath);
        suite.Cases.Should().NotBeEmpty();

        var evaluator = new TypoBenchmarkEvaluator(fixture.Engine);
        TypoBenchmarkReport report = evaluator.Evaluate("EXTERNAL MASTER BENCHMARK (uk_UA_typo_benchmark_v1.json)", suite.Cases);
        output.WriteLine(report.FormattedReport);

        report.Top1Accuracy.Should().BeGreaterThanOrEqualTo(0.90, report.FormattedReport);
        report.Top3Accuracy.Should().BeGreaterThanOrEqualTo(0.97, report.FormattedReport);
        report.MeanReciprocalRank.Should().BeGreaterThanOrEqualTo(0.93, report.FormattedReport);
        report.AbstentionAccuracy.Should().BeGreaterThanOrEqualTo(0.95, report.FormattedReport);
    }

    [Fact]
    public void ExternalNegativeImmunityJson_WhenPresent_MaintainsLowFalsePositiveRate()
    {
        string? resolvedPath = TryResolveOptionalBenchmarkFile(NegativeImmunityRelativePath);
        if (resolvedPath is null)
        {
            output.WriteLine($"Optional user-generated negative suite '{NegativeImmunityRelativePath}' not present yet; skipping external negative gate.");
            return;
        }

        NegativeImmunitySuite suite = JsonLoader.LoadSingle<NegativeImmunitySuite>(NegativeImmunityRelativePath);
        suite.Cases.Should().NotBeEmpty();

        var evaluator = new TypoBenchmarkEvaluator(fixture.Engine);
        NegativeImmunityReport report = evaluator.EvaluateNegativeImmunity("EXTERNAL NEGATIVE IMMUNITY (uk_UA_negative_immunity_v1.json)", suite.Cases);
        output.WriteLine(report.FormattedReport);

        report.FalsePositiveRate.Should().BeLessThanOrEqualTo(0.003, report.FormattedReport);
    }

    private static string? TryResolveOptionalBenchmarkFile(string relativePath)
    {
        string baseDir = AppContext.BaseDirectory;
        string direct = Path.GetFullPath(Path.Combine(baseDir, relativePath));
        if (File.Exists(direct))
            return direct;

        string parent = Path.GetFullPath(Path.Combine(baseDir, "../../../", relativePath));
        return File.Exists(parent) ? parent : null;
    }

    private List<TypoBenchmarkCase> BuildSynthetic13DomainBenchmarkCases()
    {
        bool hasAnagram = !fixture.InitializationReport.Warnings.Any(static w => w.Code == "UK_ANAGRAM_MISSING");
        var list = new List<TypoBenchmarkCase>
        {
            // Domain A: Motor & Mechanical
            Make("A-01", "TYP-A01", "A", "Це првит усім.", "првит", "привіт", "Це привіт усім."),
            Make("A-02", "TYP-A05", "A", "Нова кнтга лежить.", "кнтга", "книга", "Нова книга лежить."),
            Make("A-03", "TYP-A09", "A", "Передаю прмивіт друзям.", "прмивіт", "привіт", "Передаю привіт друзям."),
            Make("A-04", "TYP-A11", "A", "Передаю приввіт друзям.", "приввіт", "привіт", "Передаю привіт друзям."),
            Make("A-05", "TYP-A12", "A", "Шоооо це було?", "Шоооо", "Шо", "Шо це було?"),
            Make("A-06", "TYP-A13", "A", "Прииивіііт, друже!", "Прииивіііт", "Привіт", "Привіт, друже!"),
            Make("A-07", "TYP-A20", "A", "Купили новий компютер.", "компютер", "комп'ютер", "Купили новий комп'ютер."),
            Make("A-08", "TYP-A21", "A", "Дитина грає у м1яч.", "м1яч", "м'яч", "Дитина грає у м'яч."),

            // Domain B: Sequencing & Permutation
            Make("B-01", "TYP-B01", "B", "Помилка валіадції даних.", "валіадції", "валідації", "Помилка валідації даних."),
            Make("B-02", "TYP-B11", "B", "Треба систематитизувати дані.", "систематитизувати", "систематизувати", "Треба систематизувати дані."),

            // Domain C: Ukrainian Orthography
            Make("C-01", "TYP-C04", "C", "Новий діректор прийшов.", "діректор", "директор", "Новий директор прийшов."),
            Make("C-02", "TYP-C06", "C", "Це дуже радістний день.", "радістний", "радісний", "Це дуже радісний день."),
            Make("C-03", "TYP-C08", "C", "Це важливе житя.", "житя", "життя", "Це важливе життя."),
            Make("C-04", "TYP-C11", "C", "З любовью до світу.", "любовью", "любов'ю", "З любов'ю до світу."),
            Make("C-05", "TYP-C12", "C", "Велике св'ято настало.", "св'ято", "свято", "Велике свято настало."),
            Make("C-06", "TYP-C13", "C", "Він вирішив зказати правду.", "зказати", "сказати", "Він вирішив сказати правду."),
            Make("C-07", "TYP-C14", "C", "Потрібно росписати план.", "росписати", "розписати", "Потрібно розписати план."),
            Make("C-08", "TYP-C16", "C", "Це робиця дуже швидко.", "робиця", "робиться", "Це робиться дуже швидко."),
            Make("C-09", "TYP-C17", "C", "Досвідчений будівельщик працює.", "будівельщик", "будівельник", "Досвідчений будівельник працює."),

            // Domain D: Word Boundary & Spacing
            Make("D-01", "TYP-D01", "D", "Скажи привітсвіт сьогодні.", "привітсвіт", "привіт світ", "Скажи привіт світ сьогодні."),
            Make("D-02", "TYP-D04", "D", "Вибач, але янезнаю відповіді.", "янезнаю", "я не знаю", "Вибач, але я не знаю відповіді."),
            Make("D-03", "TYP-D06", "D", "Веселий при віт друзям.", "при віт", "привіт", "Веселий привіт друзям."),
            Make("D-04", "TYP-D07", "D", "Ми живемо вм істі.", "вм істі", "в місті", "Ми живемо в місті."),
            Make("D-05", "TYP-D13", "D", "Він говорить поукраїнськи.", "поукраїнськи", "по-українськи", "Він говорить по-українськи."),
            Make("D-06", "TYP-D11", "D", "Оберіть будь який варіант.", "будь який", "будь-який", "Оберіть будь-який варіант."),

            // Domain E: Punctuation
            Make("E-01", "TYP-E04", "E", "Почекай трохи....", "....", "...", "Почекай трохи..."),
            Make("E-02", "TYP-E06", "E", "Він сказав прив,т усім.", "прив,т", "привіт", "Він сказав привіт усім."),
            Make("E-03", "TYP-E10", "E", "Дитина грає у м`яч.", "м`яч", "м'яч", "Дитина грає у м'яч."),

            // Domain F: Layout & Script Artifacts
            Make("F-01", "TYP-F01", "F", "Він сказав ghbdsn усім.", "ghbdsn", "привіт", "Він сказав привіт усім."),
            Make("F-02", "TYP-F04", "F", "Моя рідна украына.", "украына", "україна", "Моя рідна україна."),
            Make("F-03", "TYP-F05", "F", "Це наше прaво.", "прaво", "право", "Це наше право."),
            Make("F-04", "TYP-F06", "F", "Цікава кн1га лежить.", "кн1га", "книга", "Цікава книга лежить."),

            // Domain G: Casing
            Make("G-01", "TYP-G01", "G", "пРИВІТ усім друзям.", "пРИВІТ", "Привіт", "Привіт усім друзям."),
            Make("G-02", "TYP-G02", "G", "ПРивіт усім друзям.", "ПРивіт", "Привіт", "Привіт усім друзям."),

            // Domain H: Compound & Chained
            Make("H-01", "TYP-H02", "H", "Привуууут, друже!", "Привуууут", "Привіт", "Привіт, друже!"),
            Make("H-02", "TYP-H04", "H", "Таааакдобре вийшло!", "Таааакдобре", "Так добре", "Таааакдобре" == "" ? "" : "Так добре вийшло!"),
            Make("H-03", "TYP-H05", "H", "Сказав првитсвіт голосно.", "првитсвіт", "привіт світ", "Сказав привіт світ голосно."),
            Make("H-04", "TYP-H12", "H", "Треба смистемватизувати дані.", "смистемватизувати", "систематизувати", "Треба систематизувати дані."),
            Make("H-05", "TYP-H16", "H", "пРВИТ, як справи?", "пРВИТ", "Привіт", "Привіт, як справи?"),

            // Domain I: Real-Word Contextual Errors
            Make("I-01", "TYP-I06", "I", "Вибач, але я на знаю відповіді.", "на", "не", "Вибач, але я не знаю відповіді."),
            Make("I-02", "TYP-I17", "I", "Він море прийти завтра.", "море", "може", "Він може прийти завтра."),
            Make("I-03", "TYP-I19", "I", "Він бачить мине щодня.", "мине", "мене", "Він бачить мене щодня."),
            Make("I-04", "TYP-I20", "I", "Візьмемо на приклад цю книгу.", "на приклад", "наприклад", "Візьмемо наприклад цю книгу."),

            // Domain J: OS & Layout Variants
            Make("J-01", "TYP-J01", "J", "Дитина грає у мґяч.", "мґяч", "м'яч", "Дитина грає у м'яч."),
            Make("J-02", "TYP-J10", "J", "Я yt знаю відповіді.", "yt", "не", "Я не знаю відповіді."),
            Make("J-03", "TYP-J04", "J", "Що7", "Що7", "Що?", "Що?"),
            Make("J-04", "TYP-J12", "J", "Як справи&", "справи&", "справи?", "Як справи?"),

            // Domain K: Mobile & Touch
            Make("K-01", "TYP-K01", "K", "Перевір докумен и завтра.", "докумен и", "документи", "Перевір документи завтра."),
            Make("K-02", "TYP-K02", "K", "Сказав добриймдень усім.", "добриймдень", "добрий день", "Сказав добрий день усім."),
            Make("K-03", "TYP-K06", "K", "Рідна украіна процвітає.", "украіна", "україна", "Рідна україна процвітає."),
            Make("K-04", "TYP-K07", "K", "Моя у4раїна чудова.", "у4раїна", "україна", "Моя україна чудова."),
            Make("K-05", "TYP-K16", "K", "Вивчаю програмуваннявання щодня.", "програмуваннявання", "програмування", "Вивчаю програмування щодня."),

            // Domain L: Advanced Punctuation & Quotes
            Make("L-01", "TYP-L01", "L", "Він сказав «Привіт\".", "\"", "»", "Він сказав «Привіт»."),
            Make("L-02", "TYP-L02", "L", "Він сказав »Привіт«.", "»Привіт«", "«»", "Він сказав «Привіт»."),
            Make("L-03", "TYP-L06", "L", "Ось (приклад)текст для перевірки.", ")текст", ") текст", "Ось (приклад) текст для перевірки."),
            Make("L-04", "TYP-L11", "L", "Якщо так,— то добре.", ",—", ", —", "Якщо так, — то добре."),

            // Domain M: Encoding, Stutter, Transliteration & Abstention
            Make("M-01", "TYP-M01", "M", "РџСЂРёРІС–С‚, світ!", "РџСЂРёРІС–С‚", "Привіт", "Привіт, світ!"),
            Make("M-02", "TYP-M02", "M", "Привіт&nbsp;світ!", "&nbsp;", " ", "Привіт світ!"),
            Make("M-03", "TYP-M12", "M", "Він сказав прив привіт.", "прив привіт", "привіт", "Він сказав привіт."),
            Make("M-04", "TYP-M13", "M", "Цікаві книги ги лежать.", "книги ги", "книги", "Цікаві книги лежать."),
            Make("M-05", "TYP-M14", "M", "Він написав pryvit усім.", "pryvit", "привіт", "Він написав привіт усім."),
            new TypoBenchmarkCase
            {
                Id = "M-06",
                ErrorClassId = "TYP-M11",
                Domain = "M",
                SeverityTier = "Abstention",
                Input = "Він випадково натиснув аівпаівп на клавіатурі.",
                TargetSpanText = "аівпаівп",
                ExpectAbstention = true,
                VerifyConvergence = false
            }
        };

        if (hasAnagram)
            list.Add(Make("B-03", "TYP-B05", "B", "Нам потрібно стисематизувати дані.", "стисематизувати", "систематизувати", "Нам потрібно систематизувати дані."));

        return list;
    }

    private static List<NegativeImmunityCase> BuildSyntheticNegativeImmunityCases() =>
    [
        Neg("NEG-01", "StressMarks", "Украї\u0301на — вели\u0301ка держа\u0301ва, де п'ють молоко\u0301."),
        Neg("NEG-02", "NonBreakingHyphen", "Він вільно говорить по\u2011українськи."),
        Neg("NEG-03", "ValidGeminates", "Це важливе життя, знання, відділення та тонна зерна."),
        Neg("NEG-04", "SimplificationExceptions", "Контрастний баластний форпостний шістнадцять."),
        Neg("NEG-05", "ValidReduplications", "Ледь ледь чути тихо тихо білий білий сніг."),
        Neg("NEG-06", "ValidSeparatePhrases", "Будь ласка, все одно у разі потреби зателефонуй."),
        Neg("NEG-07", "Pravopys163Ellipsis", "Що ти кажеш?!.. Неймовірно!.. Справді?.."),
        Neg("NEG-08", "TechAndBrands", "Ми використовуємо iPhone, macOS, GitHub, ПриватБанк, 3D, 4K, 16px та document.pdf."),
        Neg("NEG-09", "IntentionalRussianQuote", "Привет, как твои дела сегодня вечером?"),
        Neg("NEG-10", "ValidNumericRanges", "Період 10–20 років, ціна 150 грн, швидкість 72 км/год."),
        Neg("NEG-11", "ValidAbbreviations", "Ми поїхали у м. Львів, вул. Хрещатик, буд. 1, і т. д., а потім повернулися."),
        Neg("NEG-12", "CleanModernProse", "Сучасна українська літературна мова стрімко розвивається в науці, культурі та технологіях щодня.")
    ];

    private static TypoBenchmarkCase Make(
        string id,
        string errorClassId,
        string domain,
        string input,
        string target,
        string expectedTop1,
        string cleanOutput) =>
        new()
        {
            Id = id,
            ErrorClassId = errorClassId,
            Domain = domain,
            Input = input,
            TargetSpanText = target,
            ExpectedTop1 = expectedTop1,
            MustApplyCleanlyTo = cleanOutput,
            VerifyConvergence = true
        };

    private static NegativeImmunityCase Neg(string id, string category, string input) =>
        new()
        {
            Id = id,
            Category = category,
            Input = input,
            AllowStyleInfoOnly = true
        };
}
