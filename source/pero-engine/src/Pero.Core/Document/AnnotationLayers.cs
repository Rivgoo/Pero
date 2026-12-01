using System.Diagnostics.CodeAnalysis;
using Pero.Core.Morphology;
using Pero.Core.Text;

namespace Pero.Core.Document;

/// <summary>
/// Base contract for typed linguistic annotation layers attached to an <see cref="AnalyzedDocument"/>.
/// </summary>
public interface IAnnotationLayer
{
    string LayerId { get; }
}

/// <summary>
/// Stores morphological candidates and resolved analyses indexed by <see cref="Token.DocumentIndex"/>.
/// </summary>
public interface IMorphologyLayer : IAnnotationLayer
{
    IReadOnlyList<MorphologicalEntry> GetCandidates(int tokenDocumentIndex);
    MorphologicalEntry? GetResolved(int tokenDocumentIndex);
    bool IsKnownWord(int tokenDocumentIndex);
}

/// <summary>
/// Language-agnostic immutable descriptor of a shallow syntactic constituent span within a sentence.
/// </summary>
public readonly record struct SyntacticConstituentSpan
{
    public SyntacticConstituentSpan(
        string kind,
        int sentenceIndex,
        int startTokenDocumentIndex,
        int endTokenDocumentIndex,
        int headTokenDocumentIndex,
        bool hasAgreementConflict)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentOutOfRangeException.ThrowIfNegative(sentenceIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(startTokenDocumentIndex);
        ArgumentOutOfRangeException.ThrowIfLessThan(endTokenDocumentIndex, startTokenDocumentIndex);

        Kind = kind;
        SentenceIndex = sentenceIndex;
        StartTokenDocumentIndex = startTokenDocumentIndex;
        EndTokenDocumentIndex = endTokenDocumentIndex;
        HeadTokenDocumentIndex = headTokenDocumentIndex;
        HasAgreementConflict = hasAgreementConflict;
    }

    public string Kind { get; }
    public int SentenceIndex { get; }
    public int StartTokenDocumentIndex { get; }
    public int EndTokenDocumentIndex { get; }
    public int HeadTokenDocumentIndex { get; }
    public bool HasAgreementConflict { get; }
}

/// <summary>
/// Exposes read-only shallow syntactic constituent spans detected during morphological enrichment
/// without leaking language-specific grammatical models into <c>Pero.Core</c>.
/// </summary>
public interface ISyntacticChunkLayer : IAnnotationLayer
{
    IReadOnlyList<SyntacticConstituentSpan> GetSentenceConstituents(int sentenceIndex);
}

/// <summary>
/// Records protected non-prose fragments detected during pre-tokenization.
/// </summary>
public interface IProtectedSpanLayer : IAnnotationLayer
{
    IReadOnlyList<TextFragment> ProtectedFragments { get; }
}

/// <summary>
/// Tracks spans already resolved by pre-spelling artifact/boundary analyzers so spell-checking can skip them.
/// </summary>
public interface IArtifactClaimLayer : IAnnotationLayer
{
    bool IsClaimed(TextSpan span);
    IReadOnlyList<TextSpan> ClaimedSpans { get; }
}

/// <summary>
/// Tracks valid words confirmed elsewhere in the current document for context-consistent ranking.
/// </summary>
public interface ISessionVocabularyLayer : IAnnotationLayer
{
    bool ContainsValidWord(string normalizedWord);
    int ValidWordCount { get; }
}

/// <summary>
/// Optional sentence-scope mask permitting incremental runners to process only dirty sentences
/// while retaining surrounding context sentences in the document AST.
/// </summary>
public interface ISentenceScopeMaskLayer : IAnnotationLayer
{
    bool ShouldAnalyzeSentence(int sentenceIndex);
}

/// <summary>
/// Thread-safe per-document registry of typed <see cref="IAnnotationLayer"/> instances.
/// </summary>
public sealed class AnnotationStore
{
    private readonly Dictionary<Type, IAnnotationLayer> _layers = [];
    private readonly Lock _syncRoot = new();

    public void SetLayer<TLayer>(TLayer layer) where TLayer : class, IAnnotationLayer
    {
        ArgumentNullException.ThrowIfNull(layer);

        lock (_syncRoot)
            _layers[typeof(TLayer)] = layer;
    }

    public bool TryGetLayer<TLayer>([MaybeNullWhen(false)] out TLayer layer)
        where TLayer : class, IAnnotationLayer
    {
        lock (_syncRoot)
        {
            if (_layers.TryGetValue(typeof(TLayer), out IAnnotationLayer? raw) && raw is TLayer typed)
            {
                layer = typed;
                return true;
            }
        }

        layer = null;
        return false;
    }

    public TLayer GetRequiredLayer<TLayer>() where TLayer : class, IAnnotationLayer
    {
        if (TryGetLayer<TLayer>(out TLayer? layer))
            return layer;

        throw new InvalidOperationException($"Annotation layer '{typeof(TLayer).Name}' has not been populated.");
    }
}
