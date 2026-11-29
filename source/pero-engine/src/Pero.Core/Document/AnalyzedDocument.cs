using Pero.Core.Text;

namespace Pero.Core.Document;

/// <summary>
/// Root aggregate representing the structured linguistic model of a single analyzed document.
/// </summary>
public sealed class AnalyzedDocument
{
    public AnalyzedDocument(
        SourceText sourceText,
        string normalizedText,
        SourceMap sourceMap,
        IReadOnlyList<Token> tokens,
        IReadOnlyList<Paragraph> paragraphs,
        IReadOnlyList<Sentence> sentences,
        AnnotationStore? annotations = null)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        ArgumentNullException.ThrowIfNull(normalizedText);
        ArgumentNullException.ThrowIfNull(sourceMap);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(paragraphs);
        ArgumentNullException.ThrowIfNull(sentences);

        SourceText = sourceText;
        NormalizedText = normalizedText;
        SourceMap = sourceMap;
        Tokens = tokens;
        Paragraphs = paragraphs;
        Sentences = sentences;
        Annotations = annotations ?? new AnnotationStore();
    }

    public SourceText SourceText { get; }
    public string NormalizedText { get; }
    public SourceMap SourceMap { get; }
    public IReadOnlyList<Token> Tokens { get; }
    public IReadOnlyList<Paragraph> Paragraphs { get; }
    public IReadOnlyList<Sentence> Sentences { get; }
    public AnnotationStore Annotations { get; }
}
