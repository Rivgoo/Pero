using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Core.Pipeline;
using Pero.Engine.Data.Lexicon;
using Pero.Languages.Uk_UA.Components.Disambiguation;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components;

/// <summary>
/// Enriches documents with morphological candidates, runs disambiguation rules per sentence,
/// and publishes immutable <see cref="IMorphologyLayer"/> and <see cref="ISessionVocabularyLayer"/> annotations.
/// Honors <see cref="ISentenceScopeMaskLayer"/> while seeding valid vocabulary across all document sentences
/// so progressive Tier-2 mega-paragraph batches maintain bit-identical session-bonus parity with full analysis.
/// </summary>
public sealed class UkrainianMorphologyEnricher : IMorphologyEnricher
{
    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly IReadOnlyList<IDisambiguationRule> _rules;

    public UkrainianMorphologyEnricher(
        CompositeLexicon<UkMorphologyTag> lexicon,
        IEnumerable<IDisambiguationRule> rules)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(rules);

        _lexicon = lexicon;
        _rules = rules.ToArray();
    }

    public void Enrich(
        AnalyzedDocument document,
        IUserLexicon? userLexicon = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        document.Annotations.TryGetLayer<ISentenceScopeMaskLayer>(out ISentenceScopeMaskLayer? scopeMask);

        int tokenCount = document.Tokens.Count;
        var candidatesByToken = new IReadOnlyList<MorphologicalEntry>[tokenCount];
        var resolvedByToken = new MorphologicalEntry?[tokenCount];
        var knownMask = new bool[tokenCount];
        var sessionValidWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Sentence sentence in document.Sentences)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (scopeMask is not null && !scopeMask.ShouldAnalyzeSentence(sentence.SentenceIndex))
            {
                SeedSessionVocabularyFromSkippedSentence(sentence, userLexicon, sessionValidWords);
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
                knownMask[token.DocumentIndex] = entries.Count > 0 || isUserAccepted;
                sentenceCandidates[token.DocumentIndex] = entries;

                if (knownMask[token.DocumentIndex])
                    sessionValidWords.Add(lookupForm);
            }

            for (int i = 0; i < sentence.Tokens.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                Token token = sentence.Tokens[i];
                if (token.Kind != TokenKind.Word)
                    continue;

                IReadOnlyList<MorphologicalEntry> candidates = candidatesByToken[token.DocumentIndex];
                if (candidates.Count == 0)
                    continue;

                IReadOnlyList<MorphologicalEntry> narrowed = candidates;
                for (int r = 0; r < _rules.Count; r++)
                {
                    if (narrowed.Count <= 1)
                        break;

                    narrowed = _rules[r].Apply(sentence, token, narrowed, sentenceCandidates);
                }

                candidatesByToken[token.DocumentIndex] = narrowed;
                resolvedByToken[token.DocumentIndex] = narrowed[0];
                sentenceCandidates[token.DocumentIndex] = narrowed;
            }
        }

        document.Annotations.SetLayer<IMorphologyLayer>(
            new UkrainianMorphologyLayer(candidatesByToken, resolvedByToken, knownMask));

        document.Annotations.SetLayer<ISessionVocabularyLayer>(
            new UkrainianSessionVocabularyLayer(sessionValidWords));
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
