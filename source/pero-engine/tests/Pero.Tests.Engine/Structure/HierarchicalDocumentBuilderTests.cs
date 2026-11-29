using System.Globalization;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Lexing;
using Pero.Engine.Structure;
using Pero.Engine.Structure.Rules;
using Pero.Testing.Shared.Data.Segmentation;
using Pero.Testing.Shared.Harnesses;
using Pero.Testing.Shared.Loaders;

namespace Pero.Tests.Engine.Structure;

public sealed class HierarchicalDocumentBuilderTests : DocumentStructureTestBase
{
    public static TheoryData<SegmentationTestCase, string> StructureCases
    {
        get
        {
            SegmentationTestSuite suite = JsonLoader.LoadSingle<SegmentationTestSuite>("TestCases/Structure/HierarchicalDocumentTests.json");
            var data = new TheoryData<SegmentationTestCase, string>();
            foreach (SegmentationTestCase testCase in suite.Cases)
                data.Add(testCase, "HierarchicalDocumentTests.json");

            return data;
        }
    }

    protected override ILexer CreateLexer() =>
        new FiniteStateLexer(new LexerOptions { NormalizationCulture = new CultureInfo("uk-UA") });

    protected override IDocumentStructureBuilder CreateStructureBuilder()
    {
        var options = new StructuralBreakOptions(
            new HashSet<string>(StringComparer.Ordinal) { ".", "!", "?", "…", "...", "?!", "!?" },
            new HashSet<string>(StringComparer.Ordinal) { "»", "\"", "“", "”", ")", "]" });

        return new HierarchicalDocumentBuilder(
            options,
            [new PunctuationBoundaryRule(), new ExclamationQuestionBoundaryRule()]);
    }

    [Theory]
    [MemberData(nameof(StructureCases))]
    public void Build_HierarchicalStructureCases_ProduceExpectedParagraphsAndSentences(
        SegmentationTestCase testCase,
        string fileName) =>
        VerifyStructure(testCase, fileName);

    [Fact]
    public void Build_AssignsIndicesAndPopulatesProtectedSpanLayerExcludingProse()
    {
        var options = new StructuralBreakOptions(
            new HashSet<string>(StringComparer.Ordinal) { ".", "!" },
            new HashSet<string>(StringComparer.Ordinal) { ")" });

        var builder = new HierarchicalDocumentBuilder(options, [new PunctuationBoundaryRule()]);
        var fragments = new[]
        {
            new TextFragment("Див. ", FragmentKind.Prose, new TextSpan(0, 5)),
            new TextFragment("https://pero.ua", FragmentKind.ProtectedEntity, new TextSpan(5, 15), EntityKind.Url),
            new TextFragment("!", FragmentKind.Prose, new TextSpan(20, 1))
        };

        IReadOnlyList<Token> rawTokens = new FiniteStateLexer().Tokenize(fragments);
        AnalyzedDocument doc = builder.Build(
            new SourceText("Див. https://pero.ua!"),
            "Див. https://pero.ua!",
            SourceMap.Identity(21),
            rawTokens,
            fragments);

        for (int i = 0; i < doc.Tokens.Count; i++)
            doc.Tokens[i].DocumentIndex.Should().Be(i);

        IProtectedSpanLayer protectedLayer = doc.Annotations.GetRequiredLayer<IProtectedSpanLayer>();
        protectedLayer.ProtectedFragments.Should().ContainSingle()
            .Which.EntityKind.Should().Be(EntityKind.Url);
    }

    [Fact]
    public void Build_HonorsInternalCommaRuleAndExclamationQuestionTerminators()
    {
        IDocumentStructureBuilder builder = CreateStructureBuilder();
        const string text = "Слово., далі! Супер?! Клас.";
        var source = new SourceText(text);
        IReadOnlyList<Token> tokens = CreateLexer().Tokenize([new TextFragment(text, FragmentKind.Prose, new TextSpan(0, text.Length))]);

        AnalyzedDocument doc = builder.Build(source, text, SourceMap.Identity(text.Length), tokens, []);

        doc.Sentences.Select(static s => s.ToString()).Should().Equal("Слово., далі!", " Супер?!", " Клас.");
    }
}
