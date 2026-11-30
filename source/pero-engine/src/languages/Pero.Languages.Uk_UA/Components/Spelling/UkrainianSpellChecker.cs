using System.Text;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Pipeline;
using Pero.Engine.Analysis;
using Pero.Engine.Data.Caching;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Fuzzy;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Spelling.SymSpell;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Spelling;

public sealed class UkrainianSpellCheckerOptions
{
    public int MinCandidatesBeforeSymSpell { get; init; } = 3;
    public int MinSplitWordLength { get; init; } = 4;
    public bool EnableDeepFuzzyByDefault { get; init; } = true;
    public float HomoglyphDirectEditCost { get; init; } = 0.05f;
    public float HomoglyphDirectConfidence { get; init; } = 0.95f;
    public int CandidateCacheCapacityPerGeneration { get; init; } = 2_048;
}

/// <summary>
/// Context-aware Ukrainian spell-checker featuring a thread-safe context-free candidate generation cache,
/// pre-spelling claim checks, layered user exceptions, abbreviation detection, and log-linear context ranking.
/// </summary>
public sealed class UkrainianSpellChecker : ISpellChecker
{
    private const char CanonicalApostrophe = '\'';

    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly ThreadSafeFuzzyMatcher<UkMorphologyTag> _fuzzyMatcher;
    private readonly VirtualSymSpellEngine<UkMorphologyTag> _symSpell;
    private readonly LogLinearCandidateRanker<UkMorphologyTag> _ranker;
    private readonly IReadOnlyList<ISpellingHeuristic> _heuristics;
    private readonly ArtifactsProfile _artifactsProfile;
    private readonly UkrainianSpellCheckerOptions _options;
    private readonly IUkrainianSegmentationProfile? _segmentationProfile;
    private readonly BoundedLookupCache<SpellCandidateCacheKey, CorrectionCandidate<UkMorphologyTag>[]> _candidateCache;

    public UkrainianSpellChecker(
        CompositeLexicon<UkMorphologyTag> lexicon,
        ThreadSafeFuzzyMatcher<UkMorphologyTag> fuzzyMatcher,
        VirtualSymSpellEngine<UkMorphologyTag> symSpell,
        LogLinearCandidateRanker<UkMorphologyTag> ranker,
        IEnumerable<ISpellingHeuristic> heuristics,
        ArtifactsProfile artifactsProfile,
        UkrainianSpellCheckerOptions? options = null,
        IUkrainianSegmentationProfile? segmentationProfile = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(fuzzyMatcher);
        ArgumentNullException.ThrowIfNull(symSpell);
        ArgumentNullException.ThrowIfNull(ranker);
        ArgumentNullException.ThrowIfNull(heuristics);
        ArgumentNullException.ThrowIfNull(artifactsProfile);

        _lexicon = lexicon;
        _fuzzyMatcher = fuzzyMatcher;
        _symSpell = symSpell;
        _ranker = ranker;
        _heuristics = heuristics.ToArray();
        _artifactsProfile = artifactsProfile;
        _options = options ?? new UkrainianSpellCheckerOptions();
        _segmentationProfile = segmentationProfile;
        _candidateCache = new BoundedLookupCache<SpellCandidateCacheKey, CorrectionCandidate<UkMorphologyTag>[]>(
            Math.Max(128, _options.CandidateCacheCapacityPerGeneration));
    }

    public IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingErrorId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingUnknownWordId)
    ];

    public void ClearCache() => _candidateCache.Clear();

    public void Check(AnalyzedDocument document, IAnalysisContext context, IDiagnosticCollector collector)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(collector);

        bool checkSpellingError = collector.IsRuleEnabled(UkrainianRuleCatalog.SpellingErrorId);
        bool checkUnknownWord = collector.IsRuleEnabled(UkrainianRuleCatalog.SpellingUnknownWordId);

        if (!checkSpellingError && !checkUnknownWord)
            return;

        document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphLayer);
        document.Annotations.TryGetLayer<IArtifactClaimLayer>(out IArtifactClaimLayer? claimLayer);
        document.Annotations.TryGetLayer<ISentenceScopeMaskLayer>(out ISentenceScopeMaskLayer? scopeMask);

        bool deepFuzzyEnabled = ResolveDeepFuzzyEnabled(context.Profile);
        var heuristicBuffer = new List<HeuristicCandidate>(8);
        var candidateMap = new Dictionary<string, CorrectionCandidate<UkMorphologyTag>>(StringComparer.Ordinal);

        foreach (Token token in document.Tokens)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            if (token.Kind != TokenKind.Word)
                continue;

            if (scopeMask is not null && token.SentenceIndex >= 0 && !scopeMask.ShouldAnalyzeSentence(token.SentenceIndex))
                continue;

            if (morphLayer is not null && morphLayer.IsKnownWord(token.DocumentIndex))
                continue;

            string normalizedApostrophes = NormalizeApostrophes(token.NormalizedText);
            if (_lexicon.IsKnownWord(normalizedApostrophes.AsSpan(), context.UserLexicon, context.Profile.SessionIgnoredWords))
                continue;

            if (IsKnownDotAbbreviation(document, token))
                continue;

            if (claimLayer is not null && claimLayer.IsClaimed(token.Span))
            {
                if (context.IsInspectionMode)
                    context.RecordSpellCheckTrace(new SpellCheckTrace(token.Text, token.Span, SkippedAsClaimed: true, SkippedAsNonNative: false, []));

                continue;
            }

            bool hasHomoglyphs = ContainsMappedLatinHomoglyph(token.Text);
            if (!hasHomoglyphs && ContainsNonUkrainianChars(normalizedApostrophes))
            {
                if (context.IsInspectionMode)
                    context.RecordSpellCheckTrace(new SpellCheckTrace(token.Text, token.Span, SkippedAsClaimed: false, SkippedAsNonNative: true, []));

                continue;
            }

            string searchTarget = hasHomoglyphs
                ? NormalizeApostrophes(CleanHomoglyphs(token.Text).ToLower(UkrainianLexer.UkCulture))
                : normalizedApostrophes;
            char userApostropheStyle = DetectUserApostrophe(token.Text);

            CorrectionCandidate<UkMorphologyTag>[] candidates = CollectOrGetCachedCandidates(
                searchTarget,
                hasHomoglyphs,
                deepFuzzyEnabled,
                candidateMap,
                heuristicBuffer,
                context);

            IReadOnlyList<ScoredCandidate<UkMorphologyTag>> rankedCandidates;
            using (context.Telemetry.Measure("SpellCheck.ContextRanking"))
                rankedCandidates = _ranker.Rank(document, token, candidates, context.CancellationToken);

            if (context.IsInspectionMode)
            {
                var traces = new ScoredCandidateTrace[rankedCandidates.Count];
                for (int i = 0; i < rankedCandidates.Count; i++)
                    traces[i] = rankedCandidates[i].Breakdown.ToTrace(rankedCandidates[i].Candidate.Word);

                context.RecordSpellCheckTrace(new SpellCheckTrace(
                    token.Text,
                    token.Span,
                    SkippedAsClaimed: false,
                    SkippedAsNonNative: false,
                    traces));
            }

            EmitDiagnostic(
                token,
                rankedCandidates,
                userApostropheStyle,
                checkSpellingError,
                checkUnknownWord,
                context.Profile.MaxSuggestionsPerDiagnostic,
                collector);
        }
    }

    private CorrectionCandidate<UkMorphologyTag>[] CollectOrGetCachedCandidates(
        string searchTarget,
        bool hasHomoglyphs,
        bool deepFuzzyEnabled,
        Dictionary<string, CorrectionCandidate<UkMorphologyTag>> candidateMap,
        List<HeuristicCandidate> heuristicBuffer,
        IAnalysisContext context)
    {
        var cacheKey = new SpellCandidateCacheKey(searchTarget, hasHomoglyphs, deepFuzzyEnabled);
        if (_candidateCache.TryGetValue(cacheKey, out CorrectionCandidate<UkMorphologyTag>[]? cached))
            return cached;

        candidateMap.Clear();
        CollectCandidates(
            searchTarget,
            hasHomoglyphs,
            deepFuzzyEnabled,
            candidateMap,
            heuristicBuffer,
            context);

        CorrectionCandidate<UkMorphologyTag>[] materialized = candidateMap.Count == 0
            ? []
            : [.. candidateMap.Values];

        _candidateCache.Set(cacheKey, materialized);
        return materialized;
    }

    private bool IsKnownDotAbbreviation(AnalyzedDocument document, Token token)
    {
        if (_segmentationProfile is null)
            return false;

        Token? next = document.GetNextToken(token);
        if (next is not { Kind: TokenKind.Punctuation, Text: "." } ||
            !next.HasTrait(TokenTraits.AdjacentToPrevious))
        {
            return false;
        }

        string lower = token.NormalizedText;
        if (_segmentationProfile.StructuralAbbreviations.Contains(lower) ||
            _segmentationProfile.TitleAbbreviations.Contains(lower) ||
            _segmentationProfile.UnitAbbreviations.Contains(lower))
        {
            return true;
        }

        Token? prevSig = document.GetPreviousSignificantToken(token);
        if (prevSig is { Kind: TokenKind.Punctuation, Text: "." })
        {
            Token? prevWord = document.GetPreviousSignificantToken(prevSig);
            if (prevWord is { Kind: TokenKind.Word })
            {
                string composite = $"{prevWord.NormalizedText}.{lower}";
                if (_segmentationProfile.StructuralAbbreviations.Contains(composite) ||
                    _segmentationProfile.UnitAbbreviations.Contains(composite))
                {
                    return true;
                }
            }
        }
        else if (prevSig is { Kind: TokenKind.Punctuation, Text: "-" })
        {
            Token? prevDot = document.GetPreviousSignificantToken(prevSig);
            if (prevDot is { Kind: TokenKind.Punctuation, Text: "." })
            {
                Token? prevWord = document.GetPreviousSignificantToken(prevDot);
                if (prevWord is { Kind: TokenKind.Word } &&
                    _segmentationProfile.StructuralAbbreviations.Contains($"{prevWord.NormalizedText}.-{lower}"))
                {
                    return true;
                }
            }
        }

        Token? nextSigAfterDot = document.GetNextSignificantToken(next);
        if (nextSigAfterDot is { Kind: TokenKind.Word })
        {
            Token? secondDot = document.GetNextToken(nextSigAfterDot);
            if (secondDot is { Kind: TokenKind.Punctuation, Text: "." } &&
                secondDot.HasTrait(TokenTraits.AdjacentToPrevious))
            {
                string forwardComposite = $"{lower}.{nextSigAfterDot.NormalizedText}";
                if (_segmentationProfile.StructuralAbbreviations.Contains(forwardComposite) ||
                    _segmentationProfile.UnitAbbreviations.Contains(forwardComposite))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void CollectCandidates(
        string searchTarget,
        bool hasHomoglyphs,
        bool deepFuzzyEnabled,
        Dictionary<string, CorrectionCandidate<UkMorphologyTag>> candidateMap,
        List<HeuristicCandidate> heuristicBuffer,
        IAnalysisContext context)
    {
        if (hasHomoglyphs)
        {
            TryAddLexiconCandidate(
                searchTarget,
                _options.HomoglyphDirectEditCost,
                _options.HomoglyphDirectConfidence,
                "HomoglyphClean",
                candidateMap);
        }

        if (candidateMap.Count == 0 && searchTarget.Length >= _options.MinSplitWordLength)
        {
            foreach (CorrectionCandidate<UkMorphologyTag> splitCandidate in _symSpell.GetSplitCandidates(searchTarget, context.CancellationToken))
                MergeCandidate(candidateMap, splitCandidate);
        }

        using (context.Telemetry.Measure("SpellCheck.HeuristicsGeneration"))
        {
            heuristicBuffer.Clear();
            ReadOnlySpan<char> targetSpan = searchTarget.AsSpan();

            for (int h = 0; h < _heuristics.Count; h++)
                _heuristics[h].Generate(targetSpan, heuristicBuffer);

            for (int i = 0; i < heuristicBuffer.Count; i++)
            {
                HeuristicCandidate heuristic = heuristicBuffer[i];
                TryAddLexiconCandidate(
                    heuristic.Word,
                    heuristic.EditCost,
                    heuristic.Confidence,
                    heuristic.HeuristicName,
                    candidateMap);
            }
        }

        if (candidateMap.Count < _options.MinCandidatesBeforeSymSpell)
        {
            using (context.Telemetry.Measure("SpellCheck.SymSpell"))
            {
                foreach (CorrectionCandidate<UkMorphologyTag> symCandidate in _symSpell.GetCandidates(searchTarget, context.CancellationToken))
                    MergeCandidate(candidateMap, symCandidate);
            }
        }

        if (deepFuzzyEnabled && candidateMap.Count == 0)
        {
            using (context.Telemetry.Measure("SpellCheck.FuzzyMatcher"))
            {
                foreach (CorrectionCandidate<UkMorphologyTag> fuzzyCandidate in _fuzzyMatcher.Suggest(searchTarget, context.CancellationToken))
                    MergeCandidate(candidateMap, fuzzyCandidate);
            }
        }
    }

    private static void EmitDiagnostic(
        Token token,
        IReadOnlyList<ScoredCandidate<UkMorphologyTag>> rankedCandidates,
        char userApostropheStyle,
        bool checkSpellingError,
        bool checkUnknownWord,
        int maxSuggestions,
        IDiagnosticCollector collector)
    {
        var messageArgs = new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = token.Text };

        if (rankedCandidates.Count > 0)
        {
            if (!checkSpellingError)
                return;

            var fixes = new List<SuggestedFix>(Math.Min(rankedCandidates.Count, maxSuggestions));
            var seenSuggestions = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < rankedCandidates.Count && fixes.Count < maxSuggestions; i++)
            {
                ScoredCandidate<UkMorphologyTag> scored = rankedCandidates[i];
                string formatted = MatchCapitalization(
                    RestoreApostropheStyle(scored.Candidate.Word, userApostropheStyle),
                    token.Text);

                if (!seenSuggestions.Add(formatted))
                    continue;

                float confidence = Math.Clamp(1.0f / (1.0f + Math.Max(0f, scored.Breakdown.TotalEnergy)), 0.10f, 1.0f);
                SuggestedFix fix = string.Equals(scored.Candidate.Source, "SymSpell.Split", StringComparison.Ordinal)
                    ? SuggestedFix.Split(token.Span, formatted, confidence)
                    : SuggestedFix.Replace(token.Span, formatted, confidence);

                fixes.Add(fix);
            }

            if (fixes.Count > 0)
            {
                RuleDescriptor rule = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingErrorId);
                collector.Report(DiagnosticFactory.FromToken(rule, token, fixes, messageArgs, fixes[0].Confidence, "UkrainianSpellChecker"));
                return;
            }
        }

        if (!checkUnknownWord)
            return;

        RuleDescriptor unknownRule = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingUnknownWordId);
        collector.Report(DiagnosticFactory.FromToken(unknownRule, token, [], messageArgs, 0.85f, "UkrainianSpellChecker"));
    }

    private void TryAddLexiconCandidate(
        string word,
        float editCost,
        float heuristicConfidence,
        string source,
        Dictionary<string, CorrectionCandidate<UkMorphologyTag>> candidateMap)
    {
        if (!_lexicon.TryGetFrequencyAndTags(word.AsSpan(), out byte frequency, out UkMorphologyTag[] tags))
            return;

        float baseScore = editCost - (frequency * 0.025f) - (heuristicConfidence * 0.40f);
        var candidate = new CorrectionCandidate<UkMorphologyTag>(
            word,
            editCost,
            frequency,
            baseScore,
            tags,
            heuristicConfidence,
            source);

        MergeCandidate(candidateMap, candidate);
    }

    private static void MergeCandidate(
        Dictionary<string, CorrectionCandidate<UkMorphologyTag>> map,
        CorrectionCandidate<UkMorphologyTag> candidate)
    {
        if (!map.TryGetValue(candidate.Word, out CorrectionCandidate<UkMorphologyTag> existing) ||
            candidate.BaseScore < existing.BaseScore)
        {
            map[candidate.Word] = candidate;
        }
    }

    private bool ResolveDeepFuzzyEnabled(AnalysisProfile profile)
    {
        string? flag = profile.GetLanguageOption("enableDeepFuzzy");
        return flag is not null && bool.TryParse(flag, out bool parsed)
            ? parsed
            : _options.EnableDeepFuzzyByDefault;
    }

    private bool ContainsMappedLatinHomoglyph(string word)
    {
        foreach (char c in word)
        {
            if (_artifactsProfile.HomoglyphMap.ContainsKey(c))
                return true;
        }

        return false;
    }

    private string CleanHomoglyphs(string word)
    {
        var sb = new StringBuilder(word.Length);
        foreach (char c in word)
            sb.Append(_artifactsProfile.HomoglyphMap.TryGetValue(c, out char cyr) ? cyr : c);

        return sb.ToString();
    }

    private static bool ContainsNonUkrainianChars(string word)
    {
        foreach (char c in word)
        {
            if (c is (>= 'а' and <= 'щ') or (>= 'ю' and <= 'я') or 'ь' or 'і' or 'ї' or 'є' or 'ґ' or '\'' or '’' or 'ʼ' or '-')
                continue;

            return true;
        }

        return false;
    }

    private static string NormalizeApostrophes(string word) =>
        word.Replace('’', CanonicalApostrophe).Replace('ʼ', CanonicalApostrophe);

    private static char DetectUserApostrophe(string word) =>
        word.Contains('’') ? '’' : (word.Contains('ʼ') ? 'ʼ' : CanonicalApostrophe);

    private static string RestoreApostropheStyle(string suggestion, char userApostrophe) =>
        userApostrophe == CanonicalApostrophe
            ? suggestion
            : suggestion.Replace(CanonicalApostrophe, userApostrophe);

    private static string MatchCapitalization(string suggestion, string original)
    {
        if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(suggestion))
            return suggestion;

        bool hasLetter = false;
        bool allUpper = true;
        foreach (char c in original)
        {
            if (!char.IsLetter(c))
                continue;

            hasLetter = true;
            if (!char.IsUpper(c))
            {
                allUpper = false;
                break;
            }
        }

        if (hasLetter && allUpper)
            return suggestion.ToUpper(UkrainianLexer.UkCulture);

        if (char.IsUpper(original[0]))
            return char.ToUpper(suggestion[0], UkrainianLexer.UkCulture) + suggestion[1..];

        return suggestion;
    }

    private readonly record struct SpellCandidateCacheKey(
        string SearchTarget,
        bool HasHomoglyphs,
        bool DeepFuzzyEnabled);
}
