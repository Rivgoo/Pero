using Pero.Core.Identity;
using Pero.Testing.Shared.Data.Golden;
using Pero.Testing.Shared.Harnesses;
using Pero.Testing.Shared.Loaders;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Rules;

[Collection(UkrainianEngineCollection.Name)]
public sealed class StructuralIntegrityAnalyzerTests(UkrainianEngineFixture fixture)
    : EngineGoldenTestBase(fixture.Engine, LanguageCode.UkUa)
{
    public static TheoryData<GoldenTestCase, string> Cases
    {
        get
        {
            GoldenTestSuite suite = JsonLoader.LoadSingle<GoldenTestSuite>("TestCases/uk-UA/Rules/Structural/StructuralIntegrityTests.json");
            var data = new TheoryData<GoldenTestCase, string>();
            foreach (GoldenTestCase testCase in suite.Cases)
                data.Add(testCase, "StructuralIntegrityTests.json");

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Analyze_StructuralIntegrity_HandlesMultiSentenceParagraphsAndUnmatchedDelimiters(
        GoldenTestCase testCase,
        string fileName) =>
        AssertGolden(targetRuleId: null, testCase, fileName);
}
