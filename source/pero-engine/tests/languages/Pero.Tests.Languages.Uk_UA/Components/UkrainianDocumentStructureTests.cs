using System.Text.Json;
using Pero.Core.Pipeline;
using Pero.Core.Resources;
using Pero.Engine.Lexing;
using Pero.Engine.Structure;
using Pero.Engine.Structure.Rules;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Segmentation.Rules;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Testing.Shared.Data.Segmentation;
using Pero.Testing.Shared.Harnesses;
using Pero.Testing.Shared.Loaders;

namespace Pero.Tests.Languages.Uk_UA.Components;

public sealed class UkrainianDocumentStructureTests : DocumentStructureTestBase
{
    private readonly UkrainianSegmentationProfile _profile;

    public UkrainianDocumentStructureTests()
    {
        IResourceProvider provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();
        using Stream? stream = provider.OpenReadAsync("segmentation.json").AsTask().GetAwaiter().GetResult();
        stream.Should().NotBeNull();

        SegmentationAssetDto? dto = JsonSerializer.Deserialize(stream!, UkAssetsJsonContext.Default.SegmentationAssetDto);
        dto.Should().NotBeNull();
        _profile = UkrainianSegmentationProfile.FromDto(dto!);
    }

    public static TheoryData<SegmentationTestCase, string> SegmentationCases
    {
        get
        {
            var data = new TheoryData<SegmentationTestCase, string>();
            foreach ((SegmentationTestSuite suite, string fileName) in JsonLoader.Load<SegmentationTestSuite>("TestCases/uk-UA/Segmentation"))
            {
                foreach (SegmentationTestCase testCase in suite.Cases)
                    data.Add(testCase, fileName);
            }

            return data;
        }
    }

    protected override ILexer CreateLexer() => new UkrainianLexer();

    protected override CompoundLookupPredicate GetCompoundLookup() =>
        candidate => _profile.CompoundTokens.Contains(candidate.ToString());

    protected override IDocumentStructureBuilder CreateStructureBuilder()
    {
        var breakOptions = new StructuralBreakOptions(_profile.Terminators, _profile.ClosingQuotes);
        ISentenceBoundaryRule[] rules =
        [
            new PunctuationBoundaryRule(),
            new DirectSpeechBoundaryRule(_profile),
            new ExclamationQuestionBoundaryRule(),
            new EllipsisBoundaryRule(),
            new AbbreviationBoundaryRule(_profile)
        ];

        return new HierarchicalDocumentBuilder(breakOptions, rules);
    }

    [Theory]
    [MemberData(nameof(SegmentationCases))]
    public void Build_UkrainianSegmentationSuite_ProducesExpectedSentencesAndParagraphs(
        SegmentationTestCase testCase,
        string fileName) =>
        VerifyStructure(testCase, fileName);
}
