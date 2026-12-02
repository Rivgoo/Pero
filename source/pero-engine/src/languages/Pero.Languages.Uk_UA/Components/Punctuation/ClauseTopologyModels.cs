using Pero.Core.Document;

namespace Pero.Languages.Uk_UA.Components.Punctuation;

public enum MweKind : byte
{
    None = 0,
    NonCommaIdiom = 1,
    CompoundSubordinator = 2,
    MultiWordParenthetical = 3,
    PairedConjunctionOpening = 4,
    PairedConjunctionClosing = 5,
    DerivedAdverbialPreposition = 6,
    DetachedObjectPreposition = 7,
    ExplanatoryMarker = 8,
    AdditiveMarker = 9,
    PredicativeCopulaCue = 10,
    CoordinatingDisjunctive = 11,
    AdversativeConjunction = 12
}

public readonly record struct MweMatch(
    int StartTokenDocIndex,
    int EndTokenDocIndex,
    MweKind Kind,
    int InternalCommaDocIndex,
    string CanonicalPatternId);

public enum DelimiterKind : byte
{
    None = 0,
    RoundParen = 1,
    SquareBracket = 2,
    CurlyBrace = 3,
    AngleBracket = 4,
    OuterQuote = 5,
    InnerQuote = 6
}

public readonly record struct DelimiterPairSpan(
    DelimiterKind Kind,
    int ParagraphIndex,
    int OpenSentenceIndex,
    int CloseSentenceIndex,
    int OpenTokenDocIndex,
    int CloseTokenDocIndex,
    byte NestingDepth,
    bool IsMultiSentence,
    bool IsBalanced,
    bool IsReversedOrMismatched);

public readonly record struct TokenDelimiterContext(
    byte NestingDepth,
    DelimiterKind EnclosingKind,
    bool IsProtectedAtom,
    int EnclosingPairIndex);

public enum PredicateNucleusKind : byte
{
    FiniteVerb = 0,
    ImperativeVerb = 1,
    PredicativeAdverb = 2,
    ZeroCopulaNominal = 3,
    ZeroCopulaInfinitive = 4
}

public readonly record struct PredicateNucleus(
    int NucleusIndex,
    int SentenceIndex,
    PredicateNucleusKind Kind,
    int HeadTokenDocIndex,
    int AuxiliaryTokenDocIndex,
    int SubjectTokenDocIndex,
    int SpanStartTokenDocIndex,
    int SpanEndTokenDocIndex,
    int CoordinatedWithNucleusIndex,
    bool SharesSubjectWithPrevious);

public enum ClauseKind : byte
{
    Main = 0,
    Coordinated = 1,
    Subordinate = 2,
    Asyndetic = 3,
    DirectSpeech = 4,
    AuthorAttribution = 5
}

public enum PhraseIslandKind : byte
{
    None = 0,
    ParticipialPostpositive = 1,
    ParticipialPrepositive = 2,
    GerundialPhrase = 3,
    SingleGerund = 4,
    ComparativePhrase = 5,
    ParentheticalStrict = 6,
    ParentheticalAmbiguous = 7,
    VocativePhrase = 8,
    Interjection = 9,
    AffirmativeNegativeParticle = 10,
    DetachedApposition = 11,
    DetachedObject = 12,
    ClarifyingPhrase = 13
}

public readonly record struct ClauseSpan(
    int ClauseIndex,
    int SentenceIndex,
    ClauseKind Kind,
    int StartTokenLocalIndex,
    int EndTokenLocalIndex,
    int IntroducerTokenLocalIndex,
    int PredicateTokenLocalIndex,
    int SubjectTokenLocalIndex,
    int ParentClauseIndex,
    bool HasSharedLeadingAdjunct,
    bool ContainsOovToken);

public readonly record struct PhraseIsland(
    PhraseIslandKind Kind,
    int SentenceIndex,
    int StartTokenLocalIndex,
    int EndTokenLocalIndex,
    int HeadTokenLocalIndex,
    bool RequiresLeftBoundary,
    bool RequiresRightBoundary,
    bool IsSuppressedByException,
    string? PravopysRef = null);

public readonly record struct HomogeneousSeries(
    int SentenceIndex,
    IReadOnlyList<int> MemberStartLocalIndices,
    IReadOnlyList<int> MemberEndLocalIndices,
    int GeneralizingWordLocalIndex,
    bool GeneralizingWordPrecedes,
    bool HasRepeatedConjunction,
    string? RepeatedConjunctionText);

/// <summary>
/// Immutable syntactic topology snapshot constructed for a single <see cref="Sentence"/>
/// containing Stage A lexical/MWE matches, Pass 1 delimiter nesting, and Pass 2 predicate nuclei,
/// alongside forward slots for Passes 3-5 (islands, series, and clause tree).
/// </summary>
public sealed class SentenceTopology
{
    public SentenceTopology(
        int sentenceIndex,
        int tokenStartDocIndex,
        IReadOnlyList<PunctuationTokenFlags> tokenFlags,
        IReadOnlyList<MweMatch> mweMatches,
        IReadOnlyList<DelimiterPairSpan> delimiterTree,
        IReadOnlyList<TokenDelimiterContext> delimiterContexts,
        IReadOnlyList<PredicateNucleus> predicateNuclei,
        IReadOnlyList<PhraseIsland>? islands = null,
        IReadOnlyList<HomogeneousSeries>? homogeneousSeries = null,
        IReadOnlyList<ClauseSpan>? clauses = null)
    {
        ArgumentNullException.ThrowIfNull(tokenFlags);
        ArgumentNullException.ThrowIfNull(mweMatches);
        ArgumentNullException.ThrowIfNull(delimiterTree);
        ArgumentNullException.ThrowIfNull(delimiterContexts);
        ArgumentNullException.ThrowIfNull(predicateNuclei);

        SentenceIndex = sentenceIndex;
        TokenStartDocIndex = tokenStartDocIndex;
        TokenFlags = tokenFlags;
        MweMatches = mweMatches;
        DelimiterTree = delimiterTree;
        DelimiterContexts = delimiterContexts;
        PredicateNuclei = predicateNuclei;
        Islands = islands ?? [];
        HomogeneousSeries = homogeneousSeries ?? [];
        Clauses = clauses ?? [];
    }

    public int SentenceIndex { get; }
    public int TokenStartDocIndex { get; }
    public IReadOnlyList<PunctuationTokenFlags> TokenFlags { get; }
    public IReadOnlyList<MweMatch> MweMatches { get; }
    public IReadOnlyList<DelimiterPairSpan> DelimiterTree { get; }
    public IReadOnlyList<TokenDelimiterContext> DelimiterContexts { get; }
    public IReadOnlyList<PredicateNucleus> PredicateNuclei { get; }
    public IReadOnlyList<PhraseIsland> Islands { get; }
    public IReadOnlyList<HomogeneousSeries> HomogeneousSeries { get; }
    public IReadOnlyList<ClauseSpan> Clauses { get; }
}

/// <summary>
/// Read-only document annotation layer publishing precomputed UPAS Stage A/B signals,
/// delimiter interval trees, MWE matches, and predicate nuclei for O(1) analyzer consumption.
/// </summary>
public interface IUkClauseTopologyLayer : IAnnotationLayer
{
    PunctuationTokenFlags GetTokenFlags(int tokenDocumentIndex);
    TokenDelimiterContext GetTokenDelimiterContext(int tokenDocumentIndex);
    SentenceTopology? GetSentenceTopology(int sentenceIndex);
    IReadOnlyList<MweMatch> GetSentenceMweMatches(int sentenceIndex);
    IReadOnlyList<DelimiterPairSpan> GetSentenceDelimiterTree(int sentenceIndex);
    IReadOnlyList<DelimiterPairSpan> GetParagraphDelimiterTree(int paragraphIndex);
    IReadOnlyList<PredicateNucleus> GetSentencePredicateNuclei(int sentenceIndex);
    IReadOnlyList<ClauseSpan> GetSentenceClauses(int sentenceIndex);
    IReadOnlyList<PhraseIsland> GetSentenceIslands(int sentenceIndex);
    IReadOnlyList<HomogeneousSeries> GetSentenceSeries(int sentenceIndex);
}

public sealed class UkClauseTopologyLayer : IUkClauseTopologyLayer
{
    private readonly PunctuationTokenFlags[] _tokenFlags;
    private readonly TokenDelimiterContext[] _delimiterContexts;
    private readonly SentenceTopology?[] _sentences;
    private readonly IReadOnlyList<DelimiterPairSpan>[] _paragraphDelimiters;

    public UkClauseTopologyLayer(
        PunctuationTokenFlags[] tokenFlags,
        TokenDelimiterContext[] delimiterContexts,
        SentenceTopology?[] sentences,
        IReadOnlyList<DelimiterPairSpan>[] paragraphDelimiters)
    {
        ArgumentNullException.ThrowIfNull(tokenFlags);
        ArgumentNullException.ThrowIfNull(delimiterContexts);
        ArgumentNullException.ThrowIfNull(sentences);
        ArgumentNullException.ThrowIfNull(paragraphDelimiters);

        _tokenFlags = tokenFlags;
        _delimiterContexts = delimiterContexts;
        _sentences = sentences;
        _paragraphDelimiters = paragraphDelimiters;
    }

    public string LayerId => "uk-UA.clause-topology";

    public PunctuationTokenFlags GetTokenFlags(int tokenDocumentIndex) =>
        (uint)tokenDocumentIndex < (uint)_tokenFlags.Length
            ? _tokenFlags[tokenDocumentIndex]
            : PunctuationTokenFlags.None;

    public TokenDelimiterContext GetTokenDelimiterContext(int tokenDocumentIndex) =>
        (uint)tokenDocumentIndex < (uint)_delimiterContexts.Length
            ? _delimiterContexts[tokenDocumentIndex]
            : default;

    public SentenceTopology? GetSentenceTopology(int sentenceIndex) =>
        (uint)sentenceIndex < (uint)_sentences.Length
            ? _sentences[sentenceIndex]
            : null;

    public IReadOnlyList<MweMatch> GetSentenceMweMatches(int sentenceIndex) =>
        GetSentenceTopology(sentenceIndex)?.MweMatches ?? [];

    public IReadOnlyList<DelimiterPairSpan> GetSentenceDelimiterTree(int sentenceIndex) =>
        GetSentenceTopology(sentenceIndex)?.DelimiterTree ?? [];

    public IReadOnlyList<DelimiterPairSpan> GetParagraphDelimiterTree(int paragraphIndex) =>
        (uint)paragraphIndex < (uint)_paragraphDelimiters.Length
            ? _paragraphDelimiters[paragraphIndex] ?? []
            : [];

    public IReadOnlyList<PredicateNucleus> GetSentencePredicateNuclei(int sentenceIndex) =>
        GetSentenceTopology(sentenceIndex)?.PredicateNuclei ?? [];

    public IReadOnlyList<ClauseSpan> GetSentenceClauses(int sentenceIndex) =>
        GetSentenceTopology(sentenceIndex)?.Clauses ?? [];

    public IReadOnlyList<PhraseIsland> GetSentenceIslands(int sentenceIndex) =>
        GetSentenceTopology(sentenceIndex)?.Islands ?? [];

    public IReadOnlyList<HomogeneousSeries> GetSentenceSeries(int sentenceIndex) =>
        GetSentenceTopology(sentenceIndex)?.HomogeneousSeries ?? [];
}
