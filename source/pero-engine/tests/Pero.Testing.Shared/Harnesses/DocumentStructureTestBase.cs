using FluentAssertions.Execution;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Lexing;
using Pero.Engine.Normalization;
using Pero.Engine.PreTokenization;
using Pero.Testing.Shared.Data.Segmentation;

namespace Pero.Testing.Shared.Harnesses;

/// <summary>
/// Shared test harness driving normalization, pre-tokenization, lexing, optional compound merging,
/// and hierarchical <see cref="Paragraph"/>/<see cref="Sentence"/> construction.
/// </summary>
public abstract class DocumentStructureTestBase
{
    protected virtual ITextNormalizer CreateNormalizer() => new StandardTextNormalizer();

    protected virtual IPreTokenizer CreatePreTokenizer() =>
        new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault());

    protected abstract ILexer CreateLexer();

    protected virtual CompoundLookupPredicate? GetCompoundLookup() => null;

    protected abstract IDocumentStructureBuilder CreateStructureBuilder();

    protected void VerifyStructure(SegmentationTestCase testCase, string fileName)
    {
        ArgumentNullException.ThrowIfNull(testCase);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        ITextNormalizer normalizer = CreateNormalizer();
        IPreTokenizer preTokenizer = CreatePreTokenizer();
        ILexer lexer = CreateLexer();
        IDocumentStructureBuilder structureBuilder = CreateStructureBuilder();

        var sourceText = new SourceText(testCase.Input);
        NormalizedTextResult normalized = normalizer.Normalize(sourceText);
        IReadOnlyList<TextFragment> fragments = preTokenizer.Scan(normalized.NormalizedText);
        IReadOnlyList<Token> tokens = lexer.Tokenize(fragments);

        CompoundLookupPredicate? compoundLookup = GetCompoundLookup();
        if (compoundLookup is not null)
        {
            var resolver = new LexiconCompoundResolver();
            tokens = resolver.Resolve(normalized.NormalizedText, tokens, compoundLookup);
        }

        AnalyzedDocument document = structureBuilder.Build(
            sourceText,
            normalized.NormalizedText,
            normalized.SourceMap,
            tokens,
            fragments);

        using var scope = new AssertionScope();

        string actualSentenceDump = string.Join(" | ", document.Sentences.Select(static s => $"\"{s}\""));
        document.Sentences.Should().HaveSameCount(
            testCase.ExpectedSentences,
            $"File '{fileName}', Case '{testCase.Name}': Incorrect sentence count.\nActual: {actualSentenceDump}");

        int count = Math.Min(document.Sentences.Count, testCase.ExpectedSentences.Count);
        for (int i = 0; i < count; i++)
        {
            document.Sentences[i].ToString().Should().Be(
                testCase.ExpectedSentences[i],
                $"File '{fileName}', Case '{testCase.Name}': Mismatch in sentence #{i + 1}.");
        }

        if (testCase.ExpectedParagraphs is not null)
        {
            document.Paragraphs.Should().HaveSameCount(
                testCase.ExpectedParagraphs,
                $"File '{fileName}', Case '{testCase.Name}': Incorrect paragraph count.");

            int pCount = Math.Min(document.Paragraphs.Count, testCase.ExpectedParagraphs.Count);
            for (int p = 0; p < pCount; p++)
            {
                Paragraph paragraph = document.Paragraphs[p];
                List<string> expectedParaSentences = testCase.ExpectedParagraphs[p];
                paragraph.Sentences.Select(static s => s.ToString()).Should().Equal(
                    expectedParaSentences,
                    $"File '{fileName}', Case '{testCase.Name}': Mismatch in paragraph #{p + 1}.");
            }
        }
    }
}
