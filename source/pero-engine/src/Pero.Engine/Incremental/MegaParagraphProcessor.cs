using System.Diagnostics;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Data.Caching;
using Pero.Engine.Observability;
using Pero.Engine.Pipeline;

namespace Pero.Engine.Incremental;

internal sealed class MegaSentenceRecord
{
    public required int RawStart { get; set; }
    public required int RawLength { get; init; }
    public required int NormLength { get; init; }
    public required int TokenCount { get; init; }
    public required int WordCount { get; init; }
    public required ulong ContentKeyHash { get; set; }
    public required bool TrailingContinuationCue { get; init; }
    public required string? LeadingFirstWord { get; init; }
    public required bool EndsWithWordDot { get; init; }
    public required IReadOnlyList<Token> StructuralTokens { get; init; }
    public required IReadOnlyList<Diagnostic> LocalRawDiagnostics { get; set; }
    public required string[] ValidWords { get; set; }
    public required string[] UnknownWords { get; set; }
    public required string[] UserAcceptedWords { get; set; }
    public bool IsAnalyzed { get; set; }

    public int RawEnd => RawStart + RawLength;
}

internal sealed class MegaParagraphState
{
    public string ChunkText { get; set; } = string.Empty;
    public List<MegaSentenceRecord> Sentences { get; } = [];
    public AnalyzedDocument? PendingFullDocument { get; set; }

    public int PendingSentenceCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Sentences.Count; i++)
            {
                if (!Sentences[i].IsAnalyzed)
                    count++;
            }

            return count;
        }
    }
}

/// <summary>
/// Tier 2 incremental processor for large single paragraphs (&gt; 800 chars).
/// Splits paragraphs into sentence caches, re-structures only a guarded $\pm 1$ sentence dirty window
/// around local edits, skips cache-hit sentences via <see cref="ISentenceScopeMaskLayer"/>,
/// executes paragraph-scoped <see cref="IParagraphAnalyzer"/>s on compact punctuation projections,
/// and applies final chunk arbitration.
/// </summary>
internal sealed class MegaParagraphProcessor
{
    public const int MegaParagraphThresholdChars = 800;

    private readonly CompiledPipeline _pipeline;
    private readonly IReadOnlyDictionary<RuleId, RuleDescriptor> _ruleCatalog;
    private readonly BoundedLookupCache<ulong, CachedSentencePayload> _sentenceCache = new(1_024);

    public MegaParagraphProcessor(
        CompiledPipeline pipeline,
        IReadOnlyDictionary<RuleId, RuleDescriptor> ruleCatalog)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(ruleCatalog);

        _pipeline = pipeline;
        _ruleCatalog = ruleCatalog;
    }

    public MegaParagraphOutcome Process(
        string newChunkText,
        int chunkGlobalRawStart,
        MegaParagraphState? previousState,
        AnalysisProfile profile,
        ulong profileHash,
        IUserLexicon? userLexicon,
        ulong userLexiconStamp,
        SessionVocabularyIndex sessionVocabulary,
        ViewportHint? viewport,
        double timeBudgetMs,
        long startTimestamp,
        ITelemetryCollector telemetry,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        MegaParagraphState state = previousState ?? new MegaParagraphState();

        if (state.PendingFullDocument is not null &&
            string.Equals(state.ChunkText, newChunkText, StringComparison.Ordinal))
        {
            RevalidateSentenceKeys(state.Sentences, state.ChunkText, profileHash, userLexiconStamp);
            SeedAnalyzedWordsIntoSessionVocabulary(state.Sentences, sessionVocabulary);

            return ContinuePendingFromState(
                state,
                chunkGlobalRawStart,
                profile,
                userLexicon,
                sessionVocabulary,
                viewport,
                timeBudgetMs,
                startTimestamp,
                telemetry,
                logger,
                cancellationToken);
        }

        bool canTryWarmWindow =
            previousState is not null &&
            previousState.Sentences.Count > 0 &&
            previousState.PendingFullDocument is null;

        if (canTryWarmWindow &&
            TryPrepareWarmDirtyWindow(
                previousState!,
                newChunkText,
                profileHash,
                userLexiconStamp,
                out AnalyzedDocument? windowDoc,
                out int windowRawStart,
                out List<MegaSentenceRecord>? mergedSlots,
                out Dictionary<int, int>? windowToMergedIndex))
        {
            return ExecuteDirtyWindowAndFinalize(
                state,
                newChunkText,
                windowDoc!,
                windowRawStart,
                mergedSlots!,
                windowToMergedIndex!,
                chunkGlobalRawStart,
                profile,
                profileHash,
                userLexicon,
                userLexiconStamp,
                sessionVocabulary,
                viewport,
                timeBudgetMs,
                startTimestamp,
                telemetry,
                logger,
                cancellationToken);
        }

        // Cold mega-paragraph or structural boundary shift -> build full paragraph AST once
        AnalyzedDocument fullDoc = RunStagesThroughStructure(
            newChunkText,
            profile,
            userLexicon,
            telemetry,
            logger,
            cancellationToken);

        if (fullDoc.Paragraphs.Count != 1)
        {
            return ExecuteMultiParagraphFallback(
                fullDoc,
                newChunkText,
                profile,
                userLexicon,
                sessionVocabulary,
                telemetry,
                logger,
                cancellationToken);
        }

        List<MegaSentenceRecord> slots = BuildSentenceSlots(
            fullDoc,
            newChunkText,
            windowRawStart: 0,
            profileHash,
            userLexiconStamp,
            prevParagraphTrailingCue: false);

        state.ChunkText = newChunkText;
        state.Sentences.Clear();
        state.Sentences.AddRange(slots);
        state.PendingFullDocument = fullDoc;

        SeedAnalyzedWordsIntoSessionVocabulary(state.Sentences, sessionVocabulary);

        return ContinuePendingFromState(
            state,
            chunkGlobalRawStart,
            profile,
            userLexicon,
            sessionVocabulary,
            viewport,
            timeBudgetMs,
            startTimestamp,
            telemetry,
            logger,
            cancellationToken);
    }

    public void ClearCache() => _sentenceCache.Clear();

    private MegaParagraphOutcome ContinuePendingFromState(
        MegaParagraphState state,
        int chunkGlobalRawStart,
        AnalysisProfile profile,
        IUserLexicon? userLexicon,
        SessionVocabularyIndex sessionVocabulary,
        ViewportHint? viewport,
        double timeBudgetMs,
        long startTimestamp,
        ITelemetryCollector telemetry,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        AnalyzedDocument fullDoc = state.PendingFullDocument!;
        List<int> pendingIndices = CollectPendingIndicesSortedByViewport(state.Sentences, chunkGlobalRawStart, viewport);

        if (pendingIndices.Count > 0)
        {
            bool runAll = pendingIndices.Count <= 6 || double.IsPositiveInfinity(timeBudgetMs);

            if (runAll)
            {
                ExecuteSentenceSubset(
                    fullDoc,
                    windowRawStart: 0,
                    state.Sentences,
                    pendingIndices,
                    IdentityIndexMap(fullDoc.Sentences.Count),
                    profile,
                    userLexicon,
                    sessionVocabulary,
                    telemetry,
                    logger,
                    cancellationToken);
            }
            else
            {
                const int batchSize = 5;
                int cursor = 0;
                while (cursor < pendingIndices.Count)
                {
                    int take = Math.Min(batchSize, pendingIndices.Count - cursor);
                    List<int> batch = pendingIndices.GetRange(cursor, take);
                    cursor += take;

                    ExecuteSentenceSubset(
                        fullDoc,
                        windowRawStart: 0,
                        state.Sentences,
                        batch,
                        IdentityIndexMap(fullDoc.Sentences.Count),
                        profile,
                        userLexicon,
                        sessionVocabulary,
                        telemetry,
                        logger,
                        cancellationToken);

                    if (cursor < pendingIndices.Count && Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds >= timeBudgetMs)
                        break;
                }
            }
        }

        bool isComplete = state.PendingSentenceCount == 0;
        if (isComplete)
            state.PendingFullDocument = null;

        return FinalizeChunkDiagnosticsAndStats(
            state,
            isComplete,
            profile,
            userLexicon,
            telemetry,
            logger,
            cancellationToken);
    }

    private MegaParagraphOutcome ExecuteDirtyWindowAndFinalize(
        MegaParagraphState state,
        string newChunkText,
        AnalyzedDocument windowDoc,
        int windowRawStart,
        List<MegaSentenceRecord> mergedSlots,
        Dictionary<int, int> windowToMergedIndex,
        int chunkGlobalRawStart,
        AnalysisProfile profile,
        ulong profileHash,
        IUserLexicon? userLexicon,
        ulong userLexiconStamp,
        SessionVocabularyIndex sessionVocabulary,
        ViewportHint? viewport,
        double timeBudgetMs,
        long startTimestamp,
        ITelemetryCollector telemetry,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        state.ChunkText = newChunkText;
        state.Sentences.Clear();
        state.Sentences.AddRange(mergedSlots);
        state.PendingFullDocument = null;

        RevalidateSentenceKeys(state.Sentences, newChunkText, profileHash, userLexiconStamp);
        SeedAnalyzedWordsIntoSessionVocabulary(state.Sentences, sessionVocabulary);

        var windowMisses = new List<int>();
        foreach ((int windowIdx, int mergedIdx) in windowToMergedIndex)
        {
            if (!state.Sentences[mergedIdx].IsAnalyzed)
                windowMisses.Add(windowIdx);
        }

        if (windowMisses.Count > 0)
        {
            ExecuteSentenceSubset(
                windowDoc,
                windowRawStart,
                state.Sentences,
                windowMisses,
                windowToMergedIndex,
                profile,
                userLexicon,
                sessionVocabulary,
                telemetry,
                logger,
                cancellationToken);
        }

        List<int> remaining = CollectPendingIndicesSortedByViewport(state.Sentences, chunkGlobalRawStart, viewport);
        bool isComplete = remaining.Count == 0;

        if (!isComplete && Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds < timeBudgetMs)
        {
            AnalyzedDocument fullDoc = RunStagesThroughStructure(newChunkText, profile, userLexicon, telemetry, logger, cancellationToken);
            if (fullDoc.Paragraphs.Count == 1 && fullDoc.Sentences.Count == state.Sentences.Count)
            {
                state.PendingFullDocument = fullDoc;
                return ContinuePendingFromState(
                    state,
                    chunkGlobalRawStart,
                    profile,
                    userLexicon,
                    sessionVocabulary,
                    viewport,
                    timeBudgetMs,
                    startTimestamp,
                    telemetry,
                    logger,
                    cancellationToken);
            }
        }

        return FinalizeChunkDiagnosticsAndStats(
            state,
            isComplete,
            profile,
            userLexicon,
            telemetry,
            logger,
            cancellationToken);
    }

    private bool TryPrepareWarmDirtyWindow(
        MegaParagraphState previousState,
        string newChunkText,
        ulong profileHash,
        ulong userLexiconStamp,
        out AnalyzedDocument? windowDoc,
        out int windowRawStart,
        out List<MegaSentenceRecord>? mergedSlots,
        out Dictionary<int, int>? windowToMergedIndex)
    {
        windowDoc = null;
        windowRawStart = 0;
        mergedSlots = null;
        windowToMergedIndex = null;

        if (MayContainCrossSentenceEntity(previousState.ChunkText.AsSpan()) ||
            MayContainCrossSentenceEntity(newChunkText.AsSpan()))
        {
            return false;
        }

        if (!TryComputeEditWindow(previousState.ChunkText, newChunkText, out int editStart, out int oldEnd, out int newEnd))
            return false;

        int delta = newEnd - oldEnd;
        List<MegaSentenceRecord> oldSentences = previousState.Sentences;
        int q = oldSentences.Count;
        if (q == 0)
            return false;

        int a = q - 1;
        for (int i = 0; i < q; i++)
        {
            if (oldSentences[i].RawEnd >= editStart - 1)
            {
                a = i;
                break;
            }
        }

        int b = 0;
        for (int i = q - 1; i >= 0; i--)
        {
            if (oldSentences[i].RawStart <= oldEnd + 1)
            {
                b = i;
                break;
            }
        }

        if (b < a)
            b = a;

        int aGuard = Math.Max(0, a - 1);
        int bGuard = Math.Min(q - 1, b + 1);

        int rawWinStart = oldSentences[aGuard].RawStart;
        int rawWinOldEnd = oldSentences[bGuard].RawEnd;
        int rawWinNewEnd = rawWinOldEnd + delta;

        if (rawWinStart < 0 || rawWinNewEnd <= rawWinStart || rawWinNewEnd > newChunkText.Length)
            return false;

        string windowText = newChunkText.Substring(rawWinStart, rawWinNewEnd - rawWinStart);
        windowDoc = RunStagesThroughStructure(
            windowText,
            AnalysisProfile.Default,
            userLexicon: null,
            NullTelemetryCollector.Instance,
            NullPeroLogger.Instance,
            CancellationToken.None);

        if (windowDoc.Paragraphs.Count != 1 || windowDoc.Sentences.Count == 0)
            return false;

        if (bGuard < q - 1)
        {
            Sentence lastWinSentence = windowDoc.Sentences[^1];
            TextSpan lastWinRaw = windowDoc.SourceMap.MapToRaw(lastWinSentence.Span);
            if (lastWinRaw.Length != oldSentences[bGuard].RawLength ||
                windowDoc.Paragraphs[0].Sentences[^1].Span.End != windowDoc.NormalizedText.Length)
            {
                return false;
            }
        }

        bool prevCueBeforeWindow = aGuard > 0 && oldSentences[aGuard - 1].TrailingContinuationCue;
        List<MegaSentenceRecord> windowSlots = BuildSentenceSlots(
            windowDoc,
            windowText,
            rawWinStart,
            profileHash,
            userLexiconStamp,
            prevCueBeforeWindow);

        if (bGuard < q - 1)
        {
            MegaSentenceRecord stitchedGuard = windowSlots[^1];
            MegaSentenceRecord prevGuard = oldSentences[bGuard];
            if (stitchedGuard.EndsWithWordDot ||
                stitchedGuard.TrailingContinuationCue != prevGuard.TrailingContinuationCue ||
                stitchedGuard.RawLength != prevGuard.RawLength)
            {
                return false;
            }
        }

        mergedSlots = new List<MegaSentenceRecord>(aGuard + windowSlots.Count + (q - 1 - bGuard));
        for (int i = 0; i < aGuard; i++)
            mergedSlots.Add(oldSentences[i]);

        windowToMergedIndex = new Dictionary<int, int>(windowSlots.Count);
        for (int i = 0; i < windowSlots.Count; i++)
        {
            windowToMergedIndex[i] = mergedSlots.Count;
            mergedSlots.Add(windowSlots[i]);
        }

        for (int i = bGuard + 1; i < q; i++)
        {
            MegaSentenceRecord suffix = oldSentences[i];
            suffix.RawStart += delta;
            mergedSlots.Add(suffix);
        }

        windowRawStart = rawWinStart;
        return true;
    }

    private AnalyzedDocument RunStagesThroughStructure(
        string text,
        AnalysisProfile profile,
        IUserLexicon? userLexicon,
        ITelemetryCollector telemetry,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        var context = new AnalysisExecutionContext(
            new SourceText(text),
            profile,
            userLexicon,
            _ruleCatalog,
            telemetry,
            logger,
            isInspectionMode: false,
            cancellationToken);

        _pipeline.ExecuteThroughStructure(context);
        return context.Document;
    }

    private List<MegaSentenceRecord> BuildSentenceSlots(
        AnalyzedDocument doc,
        string sourceSlice,
        int windowRawStart,
        ulong profileHash,
        ulong userLexiconStamp,
        bool prevParagraphTrailingCue)
    {
        IReadOnlyList<Sentence> sentences = doc.Sentences;
        var slots = new List<MegaSentenceRecord>(sentences.Count);
        int prevRawEnd = 0;

        for (int i = 0; i < sentences.Count; i++)
        {
            Sentence s = sentences[i];
            TextSpan mappedRaw = doc.SourceMap.MapToRaw(s.Span);
            int localRawStart = prevRawEnd;
            int localRawEnd = i == sentences.Count - 1 ? sourceSlice.Length : mappedRaw.End;
            if (localRawEnd < localRawStart)
                localRawEnd = localRawStart;

            prevRawEnd = localRawEnd;

            bool prevCue = i == 0 ? prevParagraphTrailingCue : slots[i - 1].TrailingContinuationCue;
            bool trailingCue = ComputeTrailingContinuationCue(s);
            string? leadingFirstWord = ComputeLeadingFirstWord(s);
            bool endsWithWordDot = ComputeEndsWithWordDot(s);
            string? nextFirstIfDot = endsWithWordDot && i + 1 < sentences.Count
                ? ComputeLeadingFirstWord(sentences[i + 1])
                : null;

            IReadOnlyList<Token> structuralTokens = ExtractStructuralTokens(s, doc.SourceMap, windowRawStart, localRawStart);
            int rawLength = localRawEnd - localRawStart;
            ulong contentKey = ComputeSentenceKey(
                sourceSlice.AsSpan(localRawStart, rawLength),
                prevCue,
                nextFirstIfDot,
                profileHash,
                userLexiconStamp);

            int wordCount = CountWords(s);
            var record = new MegaSentenceRecord
            {
                RawStart = windowRawStart + localRawStart,
                RawLength = rawLength,
                NormLength = s.Span.Length,
                TokenCount = s.Tokens.Count,
                WordCount = wordCount,
                ContentKeyHash = contentKey,
                TrailingContinuationCue = trailingCue,
                LeadingFirstWord = leadingFirstWord,
                EndsWithWordDot = endsWithWordDot,
                StructuralTokens = structuralTokens,
                LocalRawDiagnostics = [],
                ValidWords = [],
                UnknownWords = [],
                UserAcceptedWords = [],
                IsAnalyzed = false
            };

            if (_sentenceCache.TryGetValue(contentKey, out CachedSentencePayload? cached))
            {
                record.LocalRawDiagnostics = cached.LocalRawDiagnostics;
                record.ValidWords = cached.ValidWords;
                record.UnknownWords = cached.UnknownWords;
                record.UserAcceptedWords = cached.UserAcceptedWords;
                record.IsAnalyzed = true;
            }

            slots.Add(record);
        }

        return slots;
    }

    private void RevalidateSentenceKeys(
        List<MegaSentenceRecord> slots,
        string chunkText,
        ulong profileHash,
        ulong userLexiconStamp)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            MegaSentenceRecord slot = slots[i];
            bool prevCue = i > 0 && slots[i - 1].TrailingContinuationCue;
            string? nextFirst = slot.EndsWithWordDot && i + 1 < slots.Count ? slots[i + 1].LeadingFirstWord : null;

            ulong expectedKey = ComputeSentenceKey(
                chunkText.AsSpan(slot.RawStart, slot.RawLength),
                prevCue,
                nextFirst,
                profileHash,
                userLexiconStamp);

            if (slot.IsAnalyzed && slot.ContentKeyHash == expectedKey)
                continue;

            slot.ContentKeyHash = expectedKey;

            if (_sentenceCache.TryGetValue(expectedKey, out CachedSentencePayload? cached))
            {
                slot.LocalRawDiagnostics = cached.LocalRawDiagnostics;
                slot.ValidWords = cached.ValidWords;
                slot.UnknownWords = cached.UnknownWords;
                slot.UserAcceptedWords = cached.UserAcceptedWords;
                slot.IsAnalyzed = true;
            }
            else
            {
                slot.IsAnalyzed = false;
                slot.LocalRawDiagnostics = [];
                slot.ValidWords = [];
                slot.UnknownWords = [];
                slot.UserAcceptedWords = [];
            }
        }
    }

    private void ExecuteSentenceSubset(
        AnalyzedDocument doc,
        int windowRawStart,
        List<MegaSentenceRecord> targetSlots,
        IReadOnlyList<int> windowSentenceIndices,
        IReadOnlyDictionary<int, int> windowToSlotIndex,
        AnalysisProfile profile,
        IUserLexicon? userLexicon,
        SessionVocabularyIndex sessionVocabulary,
        ITelemetryCollector telemetry,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        var activeSet = new HashSet<int>(windowSentenceIndices);
        var maskLayer = new SentenceScopeMaskLayer(activeSet);

        var ctx = new AnalysisExecutionContext(
            doc.SourceText,
            profile,
            userLexicon,
            _ruleCatalog,
            telemetry,
            logger,
            isInspectionMode: false,
            cancellationToken)
        {
            NormalizedText = doc.NormalizedText,
            SourceMap = doc.SourceMap,
            Tokens = doc.Tokens,
            NullableDocument = doc,
            SentenceScopeMask = maskLayer,
            SuppressParagraphAnalyzers = true,
            ExternalSessionVocabulary = sessionVocabulary
        };

        _pipeline.ExecuteAnalysisAfterStructureBeforeArbitration(ctx);

        var diagnosticsPerWindowIdx = new Dictionary<int, List<Diagnostic>>(activeSet.Count);
        foreach (int idx in activeSet)
            diagnosticsPerWindowIdx[idx] = [];

        IReadOnlyList<Diagnostic> rawDiags = ctx.RawDiagnostics;
        for (int i = 0; i < rawDiags.Count; i++)
        {
            Diagnostic normDiag = rawDiags[i];
            int targetWindowIdx = FindOwningSentenceIndex(doc.Sentences, activeSet, normDiag.Span);
            if (targetWindowIdx < 0)
                continue;

            int slotIdx = windowToSlotIndex[targetWindowIdx];
            MegaSentenceRecord slot = targetSlots[slotIdx];
            int slotRelativeToWindow = slot.RawStart - windowRawStart;

            Diagnostic localRawDiag = ProjectToSentenceLocalRaw(
                normDiag,
                doc.SourceMap,
                doc.SourceText,
                slotRelativeToWindow);

            diagnosticsPerWindowIdx[targetWindowIdx].Add(localRawDiag);
        }

        doc.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphLayer);

        for (int i = 0; i < windowSentenceIndices.Count; i++)
        {
            int windowIdx = windowSentenceIndices[i];
            int slotIdx = windowToSlotIndex[windowIdx];
            MegaSentenceRecord slot = targetSlots[slotIdx];
            Sentence sent = doc.Sentences[windowIdx];

            (string[] validWords, string[] unknownWords, string[] userAcceptedWords) = ExtractSentenceWordSets(sent, morphLayer);
            IReadOnlyList<Diagnostic> rawSentenceDiags = diagnosticsPerWindowIdx[windowIdx];

            slot.ValidWords = validWords;
            slot.UnknownWords = unknownWords;
            slot.UserAcceptedWords = userAcceptedWords;
            slot.LocalRawDiagnostics = rawSentenceDiags;
            slot.IsAnalyzed = true;

            sessionVocabulary.AddWords(validWords);
            _sentenceCache.Set(
                slot.ContentKeyHash,
                new CachedSentencePayload(rawSentenceDiags, validWords, unknownWords, userAcceptedWords));
        }
    }

    private void ExecuteSentenceSubset(
        AnalyzedDocument doc,
        int windowRawStart,
        List<MegaSentenceRecord> targetSlots,
        IReadOnlyList<int> windowSentenceIndices,
        int[] windowToSlotIndex,
        AnalysisProfile profile,
        IUserLexicon? userLexicon,
        SessionVocabularyIndex sessionVocabulary,
        ITelemetryCollector telemetry,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        var dict = new Dictionary<int, int>(windowSentenceIndices.Count);
        for (int i = 0; i < windowSentenceIndices.Count; i++)
        {
            int idx = windowSentenceIndices[i];
            dict[idx] = windowToSlotIndex[idx];
        }

        ExecuteSentenceSubset(
            doc,
            windowRawStart,
            targetSlots,
            windowSentenceIndices,
            dict,
            profile,
            userLexicon,
            sessionVocabulary,
            telemetry,
            logger,
            cancellationToken);
    }

    private MegaParagraphOutcome FinalizeChunkDiagnosticsAndStats(
        MegaParagraphState state,
        bool isComplete,
        AnalysisProfile profile,
        IUserLexicon? userLexicon,
        ITelemetryCollector telemetry,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        var allRawDiagnostics = new List<Diagnostic>();
        var assembledStructuralTokens = new List<Token>();
        var allValidWords = new List<string>();
        var allUnknownWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allUserAcceptedWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        int normCount = 0;
        int tokenCount = 0;
        int wordCount = 0;

        for (int s = 0; s < state.Sentences.Count; s++)
        {
            MegaSentenceRecord slot = state.Sentences[s];
            normCount += slot.NormLength;
            tokenCount += slot.TokenCount;
            wordCount += slot.WordCount;

            if (slot.IsAnalyzed)
            {
                for (int d = 0; d < slot.LocalRawDiagnostics.Count; d++)
                    allRawDiagnostics.Add(IncrementalDocumentSession.ShiftDiagnostic(slot.LocalRawDiagnostics[d], slot.RawStart));

                allValidWords.AddRange(slot.ValidWords);
                for (int u = 0; u < slot.UnknownWords.Length; u++)
                    allUnknownWords.Add(slot.UnknownWords[u]);
                for (int a = 0; a < slot.UserAcceptedWords.Length; a++)
                    allUserAcceptedWords.Add(slot.UserAcceptedWords[a]);
            }

            for (int t = 0; t < slot.StructuralTokens.Count; t++)
            {
                Token tok = slot.StructuralTokens[t];
                var chunkSpan = new TextSpan(slot.RawStart + tok.Span.Start, tok.Span.Length);
                assembledStructuralTokens.Add(new Token(
                    tok.Text,
                    tok.NormalizedText,
                    tok.Kind,
                    chunkSpan,
                    documentIndex: assembledStructuralTokens.Count,
                    sentenceIndex: s,
                    tok.EntityKind,
                    tok.Traits));
            }
        }

        IReadOnlyList<IAnalysisComponent> postComponents = _pipeline.PostSpellingComponents;
        var paragraphSentences = new List<Sentence>(1);
        if (assembledStructuralTokens.Count > 0)
            paragraphSentences.Add(new Sentence(0, 0, assembledStructuralTokens, 0, assembledStructuralTokens.Count));

        var paragraphTokensList = assembledStructuralTokens;
        var paragraphs = new List<Paragraph>(1)
        {
            new(0, paragraphSentences, 0, paragraphSentences.Count, paragraphTokensList, 0, paragraphTokensList.Count)
        };

        var structuralDoc = new AnalyzedDocument(
            new SourceText(state.ChunkText),
            state.ChunkText,
            SourceMap.Identity(state.ChunkText.Length),
            paragraphTokensList,
            paragraphs,
            paragraphSentences);

        var structContext = new AnalysisExecutionContext(
            structuralDoc.SourceText,
            profile,
            userLexicon,
            _ruleCatalog,
            telemetry,
            logger,
            isInspectionMode: false,
            cancellationToken)
        {
            NullableDocument = structuralDoc
        };

        for (int i = 0; i < postComponents.Count; i++)
        {
            if (postComponents[i] is IParagraphAnalyzer paragraphAnalyzer &&
                HasAnyEnabledRule(postComponents[i], profile))
            {
                Paragraph targetParagraph = paragraphs[0];
                IAnalysisContext targetContext = structContext;

                if (paragraphAnalyzer is IStructuralTokenRequirement { ProjectionMode: ParagraphProjectionMode.FullParagraphTokens } &&
                    ContainsDialogueOrListCue(state.ChunkText))
                {
                    var fullCtx = new AnalysisExecutionContext(
                        new SourceText(state.ChunkText),
                        profile,
                        userLexicon,
                        _ruleCatalog,
                        telemetry,
                        logger,
                        isInspectionMode: false,
                        cancellationToken);
                    _pipeline.ExecuteThroughStructure(fullCtx);
                    if (fullCtx.NullableDocument is { Paragraphs.Count: > 0 } fullDoc)
                    {
                        targetParagraph = fullDoc.Paragraphs[0];
                        targetContext = fullCtx;
                    }
                }

                paragraphAnalyzer.Analyze(targetParagraph, targetContext, structContext.Collector);
            }
        }

        for (int i = 0; i < structContext.RawDiagnostics.Count; i++)
            allRawDiagnostics.Add(structContext.RawDiagnostics[i]);

        var warnings = new List<EngineWarning>(structContext.Warnings);

        ArbitrationOutcome outcome = _pipeline.Arbiter!.Resolve(
            structuralDoc,
            allRawDiagnostics,
            _ruleCatalog,
            profile,
            captureSuppressed: false,
            onWarning: warnings.Add,
            cancellationToken);

        var chunkStats = new DocumentStatistics(
            state.ChunkText.Length,
            normCount,
            tokenCount,
            wordCount,
            state.Sentences.Count,
            1);

        return new MegaParagraphOutcome(
            state,
            outcome.Accepted,
            chunkStats,
            allValidWords,
            allUnknownWords,
            allUserAcceptedWords,
            warnings,
            isComplete);
    }

    private MegaParagraphOutcome ExecuteMultiParagraphFallback(
        AnalyzedDocument fullDoc,
        string chunkText,
        AnalysisProfile profile,
        IUserLexicon? userLexicon,
        SessionVocabularyIndex sessionVocabulary,
        ITelemetryCollector telemetry,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        var context = new AnalysisExecutionContext(
            fullDoc.SourceText,
            profile,
            userLexicon,
            _ruleCatalog,
            telemetry,
            logger,
            isInspectionMode: false,
            cancellationToken)
        {
            NormalizedText = fullDoc.NormalizedText,
            SourceMap = fullDoc.SourceMap,
            Tokens = fullDoc.Tokens,
            NullableDocument = fullDoc,
            ExternalSessionVocabulary = sessionVocabulary
        };

        _pipeline.ExecuteAnalysisAfterStructureBeforeArbitration(context);
        ArbitrationOutcome outcome = _pipeline.Arbiter!.Resolve(
            fullDoc,
            context.RawDiagnostics,
            _ruleCatalog,
            profile,
            captureSuppressed: false,
            context.AddWarning,
            cancellationToken);

        fullDoc.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphLayer);
        var validWords = new List<string>();
        var unknownWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var userAcceptedWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int wordCount = 0;

        for (int i = 0; i < fullDoc.Tokens.Count; i++)
        {
            Token tok = fullDoc.Tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            wordCount++;
            string norm = tok.NormalizedText.Replace('’', '\'').Replace('ʼ', '\'');
            if (morphLayer is not null && morphLayer.IsKnownWord(tok.DocumentIndex))
            {
                validWords.Add(norm);
                if (morphLayer.GetCandidates(tok.DocumentIndex).Count == 0)
                    userAcceptedWords.Add(norm);
            }
            else
            {
                unknownWords.Add(norm);
            }
        }

        sessionVocabulary.AddWords(validWords);

        var stats = new DocumentStatistics(
            chunkText.Length,
            fullDoc.NormalizedText.Length,
            fullDoc.Tokens.Count,
            wordCount,
            fullDoc.Sentences.Count,
            fullDoc.Paragraphs.Count);

        return new MegaParagraphOutcome(
            new MegaParagraphState(),
            outcome.Accepted,
            stats,
            validWords,
            unknownWords,
            userAcceptedWords,
            [.. context.Warnings],
            IsComplete: true);
    }

    private static void SeedAnalyzedWordsIntoSessionVocabulary(
        List<MegaSentenceRecord> slots,
        SessionVocabularyIndex sessionVocabulary)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            MegaSentenceRecord slot = slots[i];
            if (slot.IsAnalyzed && slot.ValidWords.Length > 0)
                sessionVocabulary.AddWords(slot.ValidWords);
        }
    }

    private static List<int> CollectPendingIndicesSortedByViewport(
        List<MegaSentenceRecord> slots,
        int chunkGlobalRawStart,
        ViewportHint? viewport)
    {
        var pending = new List<int>();
        for (int i = 0; i < slots.Count; i++)
        {
            if (!slots[i].IsAnalyzed)
                pending.Add(i);
        }

        if (pending.Count > 1 && viewport.HasValue)
        {
            int localCaret = viewport.Value.CaretOffset - chunkGlobalRawStart;
            pending.Sort((leftIdx, rightIdx) =>
            {
                int dLeft = DistanceToSentence(slots[leftIdx], localCaret);
                int dRight = DistanceToSentence(slots[rightIdx], localCaret);
                int cmp = dLeft.CompareTo(dRight);
                return cmp != 0 ? cmp : leftIdx.CompareTo(rightIdx);
            });
        }

        return pending;
    }

    private static int DistanceToSentence(MegaSentenceRecord slot, int localCaret)
    {
        if (localCaret >= slot.RawStart && localCaret <= slot.RawEnd)
            return 0;

        return localCaret < slot.RawStart ? slot.RawStart - localCaret : localCaret - slot.RawEnd;
    }

    private static int[] IdentityIndexMap(int count)
    {
        int[] map = new int[count];
        for (int i = 0; i < count; i++)
            map[i] = i;

        return map;
    }

    private static IReadOnlyList<Token> ExtractStructuralTokens(
        Sentence sentence,
        SourceMap sourceMap,
        int windowRawStart,
        int localRawStart)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count == 0)
            return [];

        var includeFlags = new bool[tokens.Count];
        bool anyStructural = false;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token t = tokens[i];
            if (t.Kind is not TokenKind.Punctuation and not TokenKind.Symbol || t.Text.Length != 1)
                continue;

            includeFlags[i] = true;
            anyStructural = true;

            if (t.Text is "\"" or "'")
            {
                if (i > 0)
                    includeFlags[i - 1] = true;
                if (i + 1 < tokens.Count)
                    includeFlags[i + 1] = true;
            }
        }

        if (!anyStructural)
            return [];

        // Preserve boundary neighbors so quote disambiguation across adjacent sentences matches full Paragraph.Tokens
        includeFlags[0] = true;
        includeFlags[^1] = true;

        int sentRawStart = windowRawStart + localRawStart;
        var result = new List<Token>();

        for (int i = 0; i < tokens.Count; i++)
        {
            if (!includeFlags[i])
                continue;

            Token tok = tokens[i];
            TextSpan rawTokSpan = sourceMap.MapToRaw(tok.Span);
            int localStart = Math.Max(0, (windowRawStart + rawTokSpan.Start) - sentRawStart);
            result.Add(new Token(
                tok.Text,
                tok.NormalizedText,
                tok.Kind,
                new TextSpan(localStart, rawTokSpan.Length),
                tok.DocumentIndex,
                tok.SentenceIndex,
                tok.EntityKind,
                tok.Traits));
        }

        return result;
    }

    private static Diagnostic ProjectToSentenceLocalRaw(
        Diagnostic normDiag,
        SourceMap sourceMap,
        SourceText sourceText,
        int slotRelativeToWindow)
    {
        TextSpan rawSpan = sourceMap.MapToRaw(normDiag.Span);
        string rawOriginal = sourceText.Slice(rawSpan);
        int localStart = Math.Max(0, rawSpan.Start - slotRelativeToWindow);
        var localSpan = new TextSpan(localStart, rawSpan.Length);

        var localFixes = new SuggestedFix[normDiag.Fixes.Count];
        for (int f = 0; f < normDiag.Fixes.Count; f++)
        {
            SuggestedFix fix = normDiag.Fixes[f];
            var localEdits = new TextEdit[fix.Edits.Count];
            for (int e = 0; e < fix.Edits.Count; e++)
            {
                TextEdit edit = fix.Edits[e];
                TextSpan rawEditSpan = sourceMap.MapToRaw(edit.Span);
                int localEditStart = Math.Max(0, rawEditSpan.Start - slotRelativeToWindow);
                localEdits[e] = new TextEdit(new TextSpan(localEditStart, rawEditSpan.Length), edit.ReplacementText);
            }

            localFixes[f] = new SuggestedFix(fix.Kind, localEdits, fix.Confidence, fix.DisplayLabelKey);
        }

        return new Diagnostic(
            normDiag.RuleId,
            normDiag.Category,
            normDiag.Severity,
            localSpan,
            rawOriginal,
            localFixes,
            normDiag.MessageArgs,
            normDiag.Confidence,
            normDiag.SourceAnalyzer);
    }

    private static int FindOwningSentenceIndex(
        IReadOnlyList<Sentence> sentences,
        HashSet<int> activeSet,
        TextSpan normSpan)
    {
        foreach (int idx in activeSet)
        {
            Sentence s = sentences[idx];
            if (normSpan.Start >= s.Span.Start && normSpan.End <= s.Span.End)
                return idx;
        }

        foreach (int idx in activeSet)
        {
            if (sentences[idx].Span.IntersectsOrTouches(normSpan))
                return idx;
        }

        return -1;
    }

    private static (string[] ValidWords, string[] UnknownWords, string[] UserAcceptedWords) ExtractSentenceWordSets(
        Sentence sentence,
        IMorphologyLayer? morphLayer)
    {
        var valid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unknown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var userAccepted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < sentence.Tokens.Count; i++)
        {
            Token tok = sentence.Tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            string norm = tok.NormalizedText.Replace('’', '\'').Replace('ʼ', '\'');
            if (morphLayer is not null && morphLayer.IsKnownWord(tok.DocumentIndex))
            {
                valid.Add(norm);
                if (morphLayer.GetCandidates(tok.DocumentIndex).Count == 0)
                    userAccepted.Add(norm);
            }
            else
            {
                unknown.Add(norm);
            }
        }

        return (
            valid.Count == 0 ? [] : [.. valid],
            unknown.Count == 0 ? [] : [.. unknown],
            userAccepted.Count == 0 ? [] : [.. userAccepted]);
    }

    private static ulong ComputeSentenceKey(
        ReadOnlySpan<char> rawSentenceSlice,
        bool prevContinuationCue,
        string? nextStartsAbbrFollowup,
        ulong profileHash,
        ulong userLexiconStamp)
    {
        ulong hash = Fnv1aHash.Compute64(rawSentenceSlice);
        hash = Fnv1aHash.Combine64(hash, prevContinuationCue ? 1UL : 0UL);
        if (!string.IsNullOrEmpty(nextStartsAbbrFollowup))
            hash = Fnv1aHash.Combine64(hash, Fnv1aHash.Compute64(nextStartsAbbrFollowup.AsSpan()));

        hash = Fnv1aHash.Combine64(hash, profileHash);
        hash = Fnv1aHash.Combine64(hash, userLexiconStamp);
        return hash;
    }

    private static bool ComputeTrailingContinuationCue(Sentence sentence)
    {
        for (int i = sentence.Tokens.Count - 1; i >= 0; i--)
        {
            Token tail = sentence.Tokens[i];
            if (!tail.IsSignificant)
                continue;

            return tail.Text is "..." or "…" or ":" or "—";
        }

        return false;
    }

    private static string? ComputeLeadingFirstWord(Sentence sentence)
    {
        for (int i = 0; i < sentence.Tokens.Count; i++)
        {
            Token tok = sentence.Tokens[i];
            if (!tok.IsSignificant)
                continue;

            return tok.Kind == TokenKind.Word ? tok.NormalizedText : null;
        }

        return null;
    }

    private static bool ComputeEndsWithWordDot(Sentence sentence)
    {
        Token? lastSig = null;
        Token? prevSig = null;

        for (int i = sentence.Tokens.Count - 1; i >= 0; i--)
        {
            Token tok = sentence.Tokens[i];
            if (!tok.IsSignificant)
                continue;

            if (lastSig is null)
            {
                lastSig = tok;
            }
            else
            {
                prevSig = tok;
                break;
            }
        }

        return lastSig is { Kind: TokenKind.Punctuation, Text: "." } && prevSig is { Kind: TokenKind.Word };
    }

    private static int CountWords(Sentence sentence)
    {
        int count = 0;
        for (int i = 0; i < sentence.Tokens.Count; i++)
        {
            if (sentence.Tokens[i].Kind == TokenKind.Word)
                count++;
        }

        return count;
    }

    private static bool TryComputeEditWindow(
        string previousText,
        string nextText,
        out int start,
        out int oldEnd,
        out int newEnd)
    {
        if (string.Equals(previousText, nextText, StringComparison.Ordinal))
        {
            start = 0;
            oldEnd = 0;
            newEnd = 0;
            return false;
        }

        int minLen = Math.Min(previousText.Length, nextText.Length);
        int prefix = 0;
        while (prefix < minLen && previousText[prefix] == nextText[prefix])
            prefix++;

        int suffix = 0;
        int maxSuffix = minLen - prefix;
        while (suffix < maxSuffix &&
               previousText[previousText.Length - 1 - suffix] == nextText[nextText.Length - 1 - suffix])
        {
            suffix++;
        }

        start = prefix;
        oldEnd = previousText.Length - suffix;
        newEnd = nextText.Length - suffix;
        return true;
    }

    private static bool MayContainCrossSentenceEntity(ReadOnlySpan<char> slice) =>
        slice.Contains('{') ||
        slice.Contains('}') ||
        slice.Contains('<') ||
        slice.Contains('>') ||
        slice.Contains('*') ||
        slice.Contains('_') ||
        slice.Contains('~') ||
        (slice.Contains(';') &&
         (slice.Contains("SELECT", StringComparison.Ordinal) ||
          slice.Contains("INSERT", StringComparison.Ordinal) ||
          slice.Contains("UPDATE", StringComparison.Ordinal) ||
          slice.Contains("DELETE", StringComparison.Ordinal) ||
          slice.Contains("DROP", StringComparison.Ordinal)));

    private static bool ContainsDialogueOrListCue(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is '«' or '»' or '„' or '“' or '”' or '"' or '—' or ')' or ':')
                return true;
        }

        return false;
    }

    private static bool HasAnyEnabledRule(IAnalysisComponent component, AnalysisProfile profile)
    {
        foreach (RuleDescriptor rule in component.SupportedRules)
        {
            if (profile.IsRuleEnabled(rule))
                return true;
        }

        return false;
    }

    private sealed class SentenceScopeMaskLayer(HashSet<int> activeIndices) : ISentenceScopeMaskLayer
    {
        public string LayerId => "pero.incremental.sentence-mask";

        public bool ShouldAnalyzeSentence(int sentenceIndex) => activeIndices.Contains(sentenceIndex);
    }

    private sealed record CachedSentencePayload(
        IReadOnlyList<Diagnostic> LocalRawDiagnostics,
        string[] ValidWords,
        string[] UnknownWords,
        string[] UserAcceptedWords);
}

internal readonly record struct MegaParagraphOutcome(
    MegaParagraphState State,
    IReadOnlyList<Diagnostic> LocalArbitratedDiagnostics,
    DocumentStatistics Statistics,
    IReadOnlyList<string> ValidWords,
    IReadOnlySet<string> UnknownWords,
    IReadOnlySet<string> UserAcceptedWords,
    IReadOnlyList<EngineWarning> Warnings,
    bool IsComplete);
