using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Observability;
using Pero.Core.Text;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Observability;
using Pero.Engine.Pipeline;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Rules.Typography;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Data.Golden;
using Pero.Testing.Shared.Fakes;
using Pero.Testing.Shared.Harnesses;
using Pero.Testing.Shared.Loaders;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Rules;

[Collection(UkrainianEngineCollection.Name)]
public sealed class NumberAndUnitAnalyzerTests(UkrainianEngineFixture fixture)
    : EngineGoldenTestBase(fixture.Engine, LanguageCode.UkUa)
{
    public static TheoryData<GoldenTestCase, string> Cases
    {
        get
        {
            GoldenTestSuite suite = JsonLoader.LoadSingle<GoldenTestSuite>("TestCases/uk-UA/Rules/Typography/NumberAndUnitTests.json");
            var data = new TheoryData<GoldenTestCase, string>();
            foreach (GoldenTestCase testCase in suite.Cases)
                data.Add(testCase, "NumberAndUnitTests.json");

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Analyze_NumbersAndUnits_ProducesExpectedDiagnosticsWithoutEnDashLoops(
        GoldenTestCase testCase,
        string fileName) =>
        AssertGolden(targetRuleId: null, testCase, fileName);

    [Fact]
    public void CheckRomanNumeral_GatesAmbiguousTwoLetterUnitAbbreviationsByContextKeywords()
    {
        var baseLexicon = new FakeMorphologicalLexicon<UkMorphologyTag>(LanguageCode.UkUa);
        var composite = new CompositeLexicon<UkMorphologyTag>(baseLexicon);

        NumbersUnitsProfile numProfile = NumbersUnitsProfile.FromDto(new NumbersUnitsAssetDto
        {
            CyrillicToLatinRoman = new() { ["С"] = "C", ["М"] = "M", ["Х"] = "X", ["В"] = "V", ["І"] = "I" },
            ValidLatinRomanChars = ["I", "V", "X", "L", "C", "D", "M"],
            RomanContextKeywords = ["століття", "група"]
        }).AssertSuccess();

        UkrainianSegmentationProfile segProfile = UkrainianSegmentationProfile.FromDto(new SegmentationAssetDto
        {
            UnitAbbreviations = ["см", "хв", "мв"]
        });

        var analyzer = new NumberAndUnitAnalyzer(composite, numProfile, segProfile);

        // Context-free "СМ" -> skipped because "см" is a unit abbreviation without Roman context!
        AnalyzedDocument noContextDoc = TestDocumentFactory.FromSingleSentenceTokens(
            "Довжина 5 СМ",
            new Token("Довжина", "довжина", TokenKind.Word, new TextSpan(0, 7)),
            new Token(" ", " ", TokenKind.Whitespace, new TextSpan(7, 1)),
            new Token("5", "5", TokenKind.Number, new TextSpan(8, 1)),
            new Token(" ", " ", TokenKind.Whitespace, new TextSpan(9, 1)),
            new Token("СМ", "см", TokenKind.Word, new TextSpan(10, 2), traits: TokenTraits.AllUpper));

        var noCtx = new AnalysisExecutionContext(
            noContextDoc.SourceText, AnalysisProfile.Default, null, UkrainianRuleCatalog.RulesById,
            NullTelemetryCollector.Instance, NullPeroLogger.Instance, false, CancellationToken.None)
        {
            NullableDocument = noContextDoc
        };
        analyzer.Analyze(noContextDoc.Sentences[0], noCtx, noCtx.Collector);
        noCtx.RawDiagnostics.Should().BeEmpty();

        // Contextual "група ІХ" -> flagged as IX!
        AnalyzedDocument withContextDoc = TestDocumentFactory.FromSingleSentenceTokens(
            "група ІХ",
            new Token("група", "група", TokenKind.Word, new TextSpan(0, 5)),
            new Token(" ", " ", TokenKind.Whitespace, new TextSpan(5, 1)),
            new Token("ІХ", "іх", TokenKind.Word, new TextSpan(6, 2), traits: TokenTraits.AllUpper));

        var withCtx = new AnalysisExecutionContext(
            withContextDoc.SourceText, AnalysisProfile.Default, null, UkrainianRuleCatalog.RulesById,
            NullTelemetryCollector.Instance, NullPeroLogger.Instance, false, CancellationToken.None)
        {
            NullableDocument = withContextDoc
        };
        analyzer.Analyze(withContextDoc.Sentences[0], withCtx, withCtx.Collector);
        withCtx.RawDiagnostics.Should().ContainSingle().Which.RuleId.Should().Be(UkrainianRuleCatalog.NumRomanCyrillicId);
    }
}
