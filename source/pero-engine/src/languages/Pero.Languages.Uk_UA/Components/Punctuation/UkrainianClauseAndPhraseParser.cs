using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Punctuation;

/// <summary>
/// Deterministic O(N) Ukrainian Clause &amp; Syntactic Topology Parser (Stage B).
/// Orchestrates Passes 1-5: Delimiter &amp; Quote Interval Tree, Predicate Nucleus Identification,
/// Syntactic Island Extraction, Homogeneous Series Detection, and Stack-Based Clause Graph construction.
/// </summary>
public sealed class UkrainianClauseAndPhraseParser
{
    private readonly PredicateNucleusExtractor _predicateExtractor;
    private readonly SyntacticIslandExtractor _islandExtractor;
    private readonly HomogeneousSeriesDetector _seriesDetector;
    private readonly ClauseGraphBuilder _clauseGraphBuilder;

    public UkrainianClauseAndPhraseParser(
        PunctuationProfile profile,
        MorphologyAgreementProfile? agreementProfile = null)
    {
        ArgumentNullException.ThrowIfNull(profile);

        _predicateExtractor = new PredicateNucleusExtractor(profile, agreementProfile);
        _islandExtractor = new SyntacticIslandExtractor(profile);
        _seriesDetector = new HomogeneousSeriesDetector();
        _clauseGraphBuilder = new ClauseGraphBuilder();
    }

    public IUkClauseTopologyLayer ParseDocument(
        AnalyzedDocument document,
        PunctuationTokenFlags[] flagsByToken,
        IReadOnlyList<MweMatch>[] mweMatchesBySentence,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        IReadOnlyList<SyntacticChunk>[]? chunksBySentence = null,
        ISentenceScopeMaskLayer? scopeMask = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(flagsByToken);
        ArgumentNullException.ThrowIfNull(mweMatchesBySentence);
        ArgumentNullException.ThrowIfNull(candidatesByToken);
        ArgumentNullException.ThrowIfNull(packedByToken);

        int tokenCount = document.Tokens.Count;
        int sentenceCount = document.Sentences.Count;
        int paragraphCount = document.Paragraphs.Count;

        var delimiterContextsByToken = new TokenDelimiterContext[tokenCount];
        var sentenceDelimiterTrees = new IReadOnlyList<DelimiterPairSpan>[sentenceCount];
        var paragraphDelimiters = new IReadOnlyList<DelimiterPairSpan>[paragraphCount];
        var sentenceTopologies = new SentenceTopology?[sentenceCount];

        document.Annotations.TryGetLayer<IProtectedSpanLayer>(out IProtectedSpanLayer? protectedLayer);

        // Pass 1: Paragraph-scoped Delimiter & Quote Interval Tree (supports multi-sentence enclosures)
        for (int p = 0; p < paragraphCount; p++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Paragraph paragraph = document.Paragraphs[p];
            if (IsParagraphCompletelySkipped(paragraph, scopeMask))
            {
                paragraphDelimiters[p] = [];
                continue;
            }

            paragraphDelimiters[p] = DelimiterIntervalTreeBuilder.BuildParagraphDelimiterIntervalTree(
                paragraph.Tokens,
                p,
                paragraph.Sentences,
                flagsByToken,
                delimiterContextsByToken,
                sentenceDelimiterTrees,
                protectedLayer);
        }

        // Passes 2-5: Sentence-scoped syntactic topology construction
        for (int s = 0; s < sentenceCount; s++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (scopeMask is not null && !scopeMask.ShouldAnalyzeSentence(s))
                continue;

            Sentence sentence = document.Sentences[s];
            IReadOnlyList<MweMatch> mweMatches = (uint)s < (uint)mweMatchesBySentence.Length
                ? mweMatchesBySentence[s] ?? []
                : [];
            IReadOnlyList<DelimiterPairSpan> delimiterTree = sentenceDelimiterTrees[s] ?? [];
            IReadOnlyList<SyntacticChunk> chunks = chunksBySentence is not null && (uint)s < (uint)chunksBySentence.Length
                ? chunksBySentence[s] ?? []
                : [];

            sentenceTopologies[s] = BuildSentenceTopology(
                sentence,
                flagsByToken,
                delimiterContextsByToken,
                mweMatches,
                delimiterTree,
                candidatesByToken,
                packedByToken,
                chunks);
        }

        return new UkClauseTopologyLayer(
            flagsByToken,
            delimiterContextsByToken,
            sentenceTopologies,
            paragraphDelimiters);
    }

    public SentenceTopology ParseSentence(
        Sentence sentence,
        PunctuationTokenFlags[] flagsByToken,
        IReadOnlyList<MweMatch> mweMatches,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        IReadOnlyList<SyntacticChunk>? chunks = null,
        IProtectedSpanLayer? protectedLayer = null)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(flagsByToken);
        ArgumentNullException.ThrowIfNull(mweMatches);
        ArgumentNullException.ThrowIfNull(candidatesByToken);
        ArgumentNullException.ThrowIfNull(packedByToken);

        int maxDocIdx = sentence.Tokens.Count == 0
            ? 0
            : sentence.Tokens[^1].DocumentIndex + 1;
        int bufferLength = Math.Max(flagsByToken.Length, maxDocIdx);
        var delimiterContexts = new TokenDelimiterContext[bufferLength];
        var singleSentenceTree = new IReadOnlyList<DelimiterPairSpan>[sentence.SentenceIndex + 1];

        DelimiterIntervalTreeBuilder.BuildParagraphDelimiterIntervalTree(
            sentence.Tokens,
            paragraphIndex: 0,
            [sentence],
            flagsByToken,
            delimiterContexts,
            singleSentenceTree,
            protectedLayer);

        return BuildSentenceTopology(
            sentence,
            flagsByToken,
            delimiterContexts,
            mweMatches,
            singleSentenceTree[sentence.SentenceIndex] ?? [],
            candidatesByToken,
            packedByToken,
            chunks ?? []);
    }

    private SentenceTopology BuildSentenceTopology(
        Sentence sentence,
        PunctuationTokenFlags[] flagsByToken,
        TokenDelimiterContext[] delimiterContextsByToken,
        IReadOnlyList<MweMatch> mweMatches,
        IReadOnlyList<DelimiterPairSpan> delimiterTree,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        IReadOnlyList<SyntacticChunk> chunks)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        var sentenceFlags = new PunctuationTokenFlags[tokens.Count];
        var sentenceDelimiterContexts = new TokenDelimiterContext[tokens.Count];

        for (int i = 0; i < tokens.Count; i++)
        {
            int docIdx = tokens[i].DocumentIndex;
            sentenceFlags[i] = (uint)docIdx < (uint)flagsByToken.Length
                ? flagsByToken[docIdx]
                : PunctuationTokenFlags.None;
            sentenceDelimiterContexts[i] = (uint)docIdx < (uint)delimiterContextsByToken.Length
                ? delimiterContextsByToken[docIdx]
                : default;
        }

        IReadOnlyList<PredicateNucleus> nuclei = _predicateExtractor.IdentifyPredicateNuclei(
            sentence,
            flagsByToken,
            delimiterContextsByToken,
            mweMatches,
            candidatesByToken,
            packedByToken,
            chunks);

        IReadOnlyList<PhraseIsland> islands = _islandExtractor.ExtractIslands(
            sentence,
            flagsByToken,
            delimiterContextsByToken,
            mweMatches,
            nuclei,
            packedByToken,
            chunks);

        IReadOnlyList<HomogeneousSeries> series = _seriesDetector.DetectSeries(
            sentence,
            flagsByToken,
            delimiterContextsByToken,
            packedByToken);

        IReadOnlyList<ClauseSpan> clauses = _clauseGraphBuilder.BuildClauses(
            sentence,
            flagsByToken,
            delimiterContextsByToken,
            nuclei,
            islands);

        return new SentenceTopology(
            sentence.SentenceIndex,
            sentence.TokenStartIndex,
            sentenceFlags,
            mweMatches,
            delimiterTree,
            sentenceDelimiterContexts,
            nuclei,
            islands,
            series,
            clauses);
    }

    private static bool IsParagraphCompletelySkipped(Paragraph paragraph, ISentenceScopeMaskLayer? scopeMask)
    {
        if (scopeMask is null)
            return false;

        for (int s = 0; s < paragraph.Sentences.Count; s++)
        {
            if (scopeMask.ShouldAnalyzeSentence(paragraph.Sentences[s].SentenceIndex))
                return false;
        }

        return true;
    }
}
