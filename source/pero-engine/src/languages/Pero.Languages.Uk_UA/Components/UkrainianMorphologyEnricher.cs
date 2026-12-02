using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Observability;
using Pero.Languages.Uk_UA.Components.Disambiguation;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Components.Punctuation;
using Pero.Languages.Uk_UA.Components.Spelling.Context;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components;

/// <summary>
/// Enriches documents with morphological candidates, executes shallow phrase chunking,
/// bidirectional bitmask AC-3 constraint propagation, UPAS Stage A lexical/MWE signal tagging,
/// and UPAS Stage B clause &amp; delimiter topology parsing per sentence/paragraph, publishing immutable
/// <see cref="IMorphologyLayer"/>, <see cref="ISessionVocabularyLayer"/>,
/// <see cref="ISyntacticChunkLayer"/>, <see cref="IUkSyntacticChunkLayer"/>, and
/// <see cref="IUkClauseTopologyLayer"/> annotations.
/// Honors <see cref="ISentenceScopeMaskLayer"/> while preserving Tier-2 mega-paragraph incremental parity.
/// </summary>
public sealed class UkrainianMorphologyEnricher : IMorphologyEnricher
{
    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly IReadOnlyList<IDisambiguationRule> _rules;
    private readonly UkrainianShallowChunker? _chunker;
    private readonly Ac3MorphologicalDisambiguator? _ac3Disambiguator;
    private readonly UkrainianMweSignalTagger? _mweTagger;
    private readonly UkrainianClauseAndPhraseParser? _clauseParser;

    public UkrainianMorphologyEnricher(
        CompositeLexicon<UkMorphologyTag> lexicon,
        IEnumerable<IDisambiguationRule> rules)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(rules);

        _lexicon = lexicon;
        _rules = rules.ToArray();
    }

    public UkrainianMorphologyEnricher(
        CompositeLexicon<UkMorphologyTag> lexicon,
        IEnumerable<IDisambiguationRule> rules,
        MorphologyAgreementProfile agreementProfile,
        UkrainianShallowChunker? chunker = null,
        Ac3MorphologicalDisambiguator? ac3Disambiguator = null,
        UkrainianMweSignalTagger? mweTagger = null,
        UkrainianClauseAndPhraseParser? clauseParser = null)
        : this(lexicon, rules)
    {
        ArgumentNullException.ThrowIfNull(agreementProfile);

        _chunker = chunker ?? new UkrainianShallowChunker(agreementProfile);
        _ac3Disambiguator = ac3Disambiguator ?? new Ac3MorphologicalDisambiguator(agreementProfile, lexicon);
        _mweTagger = mweTagger;
        _clauseParser = clauseParser;
    }

    public void Enrich(
        AnalyzedDocument document,
        IUserLexicon? userLexicon = null,
        CancellationToken cancellationToken = default) =>
        Enrich(document, userLexicon, NullTelemetryCollector.Instance, cancellationToken);

    public void Enrich(
        AnalyzedDocument document,
        IUserLexicon? userLexicon,
        ITelemetryCollector telemetry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(telemetry);

        document.Annotations.TryGetLayer<ISentenceScopeMaskLayer>(out ISentenceScopeMaskLayer? scopeMask);

        int tokenCount = document.Tokens.Count;
        int sentenceCount = document.Sentences.Count;

        var candidatesByToken = new IReadOnlyList<MorphologicalEntry>[tokenCount];
        var packedByToken = new PackedUkTag[tokenCount][];
        var resolvedByToken = new MorphologicalEntry?[tokenCount];
        var knownMask = new bool[tokenCount];
        var sessionValidWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool runMorphosyntax = _chunker is not null && _ac3Disambiguator is not null;
        IReadOnlyList<SyntacticChunk>[]? chunksBySentence = runMorphosyntax ? new IReadOnlyList<SyntacticChunk>[sentenceCount] : null;
        IReadOnlyList<AgreementConflict>[]? conflictsBySentence = runMorphosyntax ? new IReadOnlyList<AgreementConflict>[sentenceCount] : null;
        Dictionary<int, UkrainianAgreementContext>? constraintsByToken = runMorphosyntax ? new Dictionary<int, UkrainianAgreementContext>() : null;

        bool runPunctuationTopology = _mweTagger is not null && _clauseParser is not null;
        PunctuationTokenFlags[]? flagsByToken = runPunctuationTopology ? new PunctuationTokenFlags[tokenCount] : null;
        IReadOnlyList<MweMatch>[]? mweMatchesBySentence = runPunctuationTopology ? new IReadOnlyList<MweMatch>[sentenceCount] : null;

        foreach (Sentence sentence in document.Sentences)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (scopeMask is not null && !scopeMask.ShouldAnalyzeSentence(sentence.SentenceIndex))
            {
                SeedSessionVocabularyFromSkippedSentence(sentence, userLexicon, sessionValidWords);
                if (runMorphosyntax)
                {
                    chunksBySentence![sentence.SentenceIndex] = [];
                    conflictsBySentence![sentence.SentenceIndex] = [];
                }

                if (runPunctuationTopology)
                    mweMatchesBySentence![sentence.SentenceIndex] = [];

                continue;
            }

            var sentenceCandidates = new Dictionary<int, IReadOnlyList<MorphologicalEntry>>(sentence.Tokens.Count);

            for (int i = 0; i < sentence.Tokens.Count; i++)
            {
                Token token = sentence.Tokens[i];
                if (token.Kind != TokenKind.Word)
                    continue;

                string lookupForm = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
                IReadOnlyList<MorphologicalEntry> entries = _lexicon.Analyze(lookupForm);
                bool isUserAccepted = userLexicon is not null &&
                    (userLexicon.Contains(token.NormalizedText.AsSpan()) || userLexicon.Contains(lookupForm.AsSpan()));

                candidatesByToken[token.DocumentIndex] = entries;
                packedByToken[token.DocumentIndex] = PackEntries(entries);
                knownMask[token.DocumentIndex] = entries.Count > 0 || isUserAccepted;
                sentenceCandidates[token.DocumentIndex] = entries;

                if (knownMask[token.DocumentIndex])
                    sessionValidWords.Add(lookupForm);
            }

            if (runMorphosyntax)
            {
                IReadOnlyList<SyntacticChunk> sentenceChunks;
                using (telemetry.Measure("Morphology.Chunking"))
                    sentenceChunks = _chunker!.ChunkSentence(sentence, packedByToken, knownMask, candidatesByToken);

                chunksBySentence![sentence.SentenceIndex] = sentenceChunks;

                IReadOnlyList<AgreementConflict> sentenceConflicts;
                using (telemetry.Measure("Morphology.Ac3Disambiguation"))
                {
                    sentenceConflicts = _ac3Disambiguator!.DisambiguateSentence(
                        sentence,
                        sentenceChunks,
                        candidatesByToken,
                        packedByToken,
                        resolvedByToken,
                        knownMask,
                        constraintsByToken!);
                }

                conflictsBySentence![sentence.SentenceIndex] = sentenceConflicts;

                for (int i = 0; i < sentence.Tokens.Count; i++)
                {
                    Token token = sentence.Tokens[i];
                    if (token.Kind == TokenKind.Word)
                        sentenceCandidates[token.DocumentIndex] = candidatesByToken[token.DocumentIndex] ?? [];
                }
            }

            ApplyLegacyDisambiguationRules(
                sentence,
                candidatesByToken,
                packedByToken,
                resolvedByToken,
                sentenceCandidates,
                runMorphosyntax,
                cancellationToken);

            if (runPunctuationTopology)
            {
                using (telemetry.Measure("Morphology.MweSignalTagging"))
                {
                    mweMatchesBySentence![sentence.SentenceIndex] = _mweTagger!.TagSentence(
                        sentence,
                        candidatesByToken,
                        packedByToken,
                        knownMask,
                        flagsByToken!);
                }
            }
        }

        document.Annotations.SetLayer<IMorphologyLayer>(
            new UkrainianMorphologyLayer(candidatesByToken, resolvedByToken, knownMask));

        document.Annotations.SetLayer<ISessionVocabularyLayer>(
            new UkrainianSessionVocabularyLayer(sessionValidWords));

        if (runMorphosyntax)
        {
            var syntacticLayer = new UkSyntacticChunkLayer(
                chunksBySentence!,
                conflictsBySentence!,
                constraintsByToken!,
                packedByToken);

            document.Annotations.SetLayer<ISyntacticChunkLayer>(syntacticLayer);
            document.Annotations.SetLayer<IUkSyntacticChunkLayer>(syntacticLayer);
        }

        if (runPunctuationTopology)
        {
            IUkClauseTopologyLayer topologyLayer;
            using (telemetry.Measure("Morphology.ClauseTopology"))
            {
                topologyLayer = _clauseParser!.ParseDocument(
                    document,
                    flagsByToken!,
                    mweMatchesBySentence!,
                    candidatesByToken,
                    packedByToken,
                    chunksBySentence,
                    scopeMask,
                    cancellationToken);
            }

            document.Annotations.SetLayer<IUkClauseTopologyLayer>(topologyLayer);
        }
    }

    private void ApplyLegacyDisambiguationRules(
        Sentence sentence,
        IReadOnlyList<MorphologicalEntry>[] candidatesByToken,
        PackedUkTag[][] packedByToken,
        MorphologicalEntry?[] resolvedByToken,
        Dictionary<int, IReadOnlyList<MorphologicalEntry>> sentenceCandidates,
        bool alreadyResolvedByAc3,
        CancellationToken cancellationToken)
    {
        for (int i = 0; i < sentence.Tokens.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Token token = sentence.Tokens[i];
            if (token.Kind != TokenKind.Word)
                continue;

            IReadOnlyList<MorphologicalEntry> candidates = candidatesByToken[token.DocumentIndex];
            if (candidates is null || candidates.Count == 0)
                continue;

            IReadOnlyList<MorphologicalEntry> narrowed = candidates;
            for (int r = 0; r < _rules.Count; r++)
            {
                if (narrowed.Count <= 1)
                    break;

                narrowed = _rules[r].Apply(sentence, token, narrowed, sentenceCandidates);
            }

            if (!ReferenceEquals(narrowed, candidates))
            {
                candidatesByToken[token.DocumentIndex] = narrowed;
                packedByToken[token.DocumentIndex] = PackEntries(narrowed);
                resolvedByToken[token.DocumentIndex] = SelectBestResolved(narrowed, packedByToken[token.DocumentIndex]);
                sentenceCandidates[token.DocumentIndex] = narrowed;
            }
            else if (!alreadyResolvedByAc3 || resolvedByToken[token.DocumentIndex] is null)
            {
                resolvedByToken[token.DocumentIndex] = narrowed[0];
            }
        }
    }

    private void SeedSessionVocabularyFromSkippedSentence(
        Sentence sentence,
        IUserLexicon? userLexicon,
        HashSet<string> sessionValidWords)
    {
        for (int i = 0; i < sentence.Tokens.Count; i++)
        {
            Token token = sentence.Tokens[i];
            if (token.Kind != TokenKind.Word)
                continue;

            string lookupForm = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
            if (_lexicon.Contains(lookupForm.AsSpan()) ||
                (userLexicon is not null &&
                 (userLexicon.Contains(token.NormalizedText.AsSpan()) || userLexicon.Contains(lookupForm.AsSpan()))))
            {
                sessionValidWords.Add(lookupForm);
            }
        }
    }

    private static PackedUkTag[] PackEntries(IReadOnlyList<MorphologicalEntry> entries)
    {
        if (entries.Count == 0)
            return [];

        var packed = new PackedUkTag[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is UkMorphologyTag ukTag)
                packed[i] = MorphBitmaskCodec.Pack(ukTag);
        }

        return packed;
    }

    private static MorphologicalEntry SelectBestResolved(
        IReadOnlyList<MorphologicalEntry> entries,
        PackedUkTag[] packed)
    {
        int bestIdx = 0;
        byte bestTier = MorphBitmaskCodec.ComputeQualityTier(packed[0]);

        for (int i = 1; i < packed.Length; i++)
        {
            byte tier = MorphBitmaskCodec.ComputeQualityTier(packed[i]);
            if (tier < bestTier)
            {
                bestTier = tier;
                bestIdx = i;
            }
        }

        return entries[bestIdx];
    }

    private sealed class UkrainianMorphologyLayer(
        IReadOnlyList<MorphologicalEntry>[] candidates,
        MorphologicalEntry?[] resolved,
        bool[] knownMask) : IMorphologyLayer
    {
        public string LayerId => "uk-UA.morphology";

        public IReadOnlyList<MorphologicalEntry> GetCandidates(int tokenDocumentIndex) =>
            (uint)tokenDocumentIndex < (uint)candidates.Length
                ? candidates[tokenDocumentIndex] ?? []
                : [];

        public MorphologicalEntry? GetResolved(int tokenDocumentIndex) =>
            (uint)tokenDocumentIndex < (uint)resolved.Length
                ? resolved[tokenDocumentIndex]
                : null;

        public bool IsKnownWord(int tokenDocumentIndex) =>
            (uint)tokenDocumentIndex < (uint)knownMask.Length && knownMask[tokenDocumentIndex];
    }

    private sealed class UkrainianSessionVocabularyLayer(HashSet<string> validWords) : ISessionVocabularyLayer
    {
        public string LayerId => "uk-UA.session-vocabulary";
        public int ValidWordCount => validWords.Count;

        public bool ContainsValidWord(string normalizedWord) =>
            !string.IsNullOrEmpty(normalizedWord) && validWords.Contains(normalizedWord);
    }
}
