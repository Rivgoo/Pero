using System.Diagnostics;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Observability;
using Pero.Core.Text;
using Pero.Engine.Observability;
using Pero.Engine.Pipeline;

namespace Pero.Engine.Incremental;

/// <summary>
/// Thread-safe incremental proofreading session executing Tier 1 guarded paragraph chunking,
/// Tier 2 mega-paragraph sentence caching, viewport-prioritized progressive time-slicing,
/// targeted user-lexicon invalidation, and self-healing delta synchronization.
/// </summary>
internal sealed class IncrementalDocumentSession
{
    private readonly Lock _syncRoot = new();
    private readonly CompiledPipeline _pipeline;
    private readonly IReadOnlyDictionary<RuleId, RuleDescriptor> _ruleCatalog;
    private readonly MegaParagraphProcessor _megaProcessor;
    private readonly SessionVocabularyIndex _sessionVocabulary = new();

    private string _currentText = string.Empty;
    private long _currentVersion;
    private ulong _lastProfileHash;
    private ulong _lastUserLexiconStamp;
    private List<ChunkSlot> _chunks = [];

    public IncrementalDocumentSession(
        string sessionKey,
        CompiledPipeline pipeline,
        IReadOnlyDictionary<RuleId, RuleDescriptor> ruleCatalog)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionKey);
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(ruleCatalog);

        SessionKey = sessionKey;
        _pipeline = pipeline;
        _ruleCatalog = ruleCatalog;
        _megaProcessor = new MegaParagraphProcessor(pipeline, ruleCatalog);
    }

    public string SessionKey { get; }

    public IncrementalAnalysisReport Execute(
        IncrementalAnalysisCommand command,
        IUserLexicon? userLexicon,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(logger);

        lock (_syncRoot)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ITelemetryCollector telemetry = command.CollectTelemetry
                ? new TelemetryCollector()
                : NullTelemetryCollector.Instance;

            long startTimestamp = Stopwatch.GetTimestamp();

            if (!TryApplySyncTransition(command, out string? nextText))
                return BuildResyncReport();

            ulong profileHash = ProfileHashCalculator.ComputeProfileHash(command.Profile);
            ulong userLexStamp = ProfileHashCalculator.ComputeUserLexiconStamp(userLexicon);

            bool profileChanged = _currentVersion > 0 && profileHash != _lastProfileHash;
            bool userLexChanged = _currentVersion > 0 && userLexStamp != _lastUserLexiconStamp;

            if (nextText is not null)
                ReconcileStructuralChunks(nextText, profileChanged, userLexChanged, userLexicon, cancellationToken);
            else if (profileChanged || userLexChanged)
                InvalidateChunksForContextChange(profileChanged, userLexChanged, userLexicon);

            _lastProfileHash = profileHash;
            _lastUserLexiconStamp = userLexStamp;

            List<int> dirtyIndices = CollectDirtyChunkIndicesSorted(command.Viewport);
            int processedCount = 0;

            if (dirtyIndices.Count > 0)
            {
                for (int i = 0; i < dirtyIndices.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    int chunkIndex = dirtyIndices[i];
                    ExecuteSingleChunk(
                        _chunks[chunkIndex],
                        command.Profile,
                        profileHash,
                        userLexicon,
                        userLexStamp,
                        command.Viewport,
                        command.TimeBudgetMs,
                        startTimestamp,
                        telemetry,
                        logger,
                        cancellationToken);

                    processedCount++;

                    if (i + 1 < dirtyIndices.Count &&
                        Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds >= command.TimeBudgetMs)
                    {
                        break;
                    }
                }
            }

            (IReadOnlyList<Diagnostic> diagnostics, DocumentStatistics statistics, IReadOnlyList<EngineWarning> warnings, int pendingCount) =
                AssembleGlobalOutput();

            return new IncrementalAnalysisReport(
                _currentVersion,
                resyncRequired: false,
                isComplete: pendingCount == 0,
                processedChunksCount: processedCount,
                pendingChunksCount: pendingCount,
                diagnostics,
                statistics,
                warnings,
                command.CollectTelemetry ? telemetry.CreateSnapshot() : null);
        }
    }

    public void Clear()
    {
        lock (_syncRoot)
        {
            _chunks.Clear();
            _sessionVocabulary.Clear();
            _megaProcessor.ClearCache();
            _currentText = string.Empty;
            _currentVersion = 0;
        }
    }

    public static Diagnostic ShiftDiagnostic(Diagnostic d, int offsetDelta)
    {
        if (offsetDelta == 0)
            return d;

        var shiftedSpan = new TextSpan(d.Span.Start + offsetDelta, d.Span.Length);
        SuggestedFix[] shiftedFixes;
        if (d.Fixes.Count == 0)
        {
            shiftedFixes = [];
        }
        else
        {
            shiftedFixes = new SuggestedFix[d.Fixes.Count];
            for (int i = 0; i < d.Fixes.Count; i++)
            {
                SuggestedFix fix = d.Fixes[i];
                var edits = new TextEdit[fix.Edits.Count];
                for (int e = 0; e < fix.Edits.Count; e++)
                {
                    TextEdit edit = fix.Edits[e];
                    edits[e] = new TextEdit(
                        new TextSpan(edit.Span.Start + offsetDelta, edit.Span.Length),
                        edit.ReplacementText);
                }

                shiftedFixes[i] = new SuggestedFix(fix.Kind, edits, fix.Confidence, fix.DisplayLabelKey);
            }
        }

        return new Diagnostic(
            d.RuleId,
            d.Category,
            d.Severity,
            shiftedSpan,
            d.OriginalText,
            shiftedFixes,
            d.MessageArgs,
            d.Confidence,
            d.SourceAnalyzer);
    }

    private bool TryApplySyncTransition(IncrementalAnalysisCommand command, out string? nextText)
    {
        nextText = null;

        switch (command.Mode)
        {
            case IncrementalSyncMode.Full:
                nextText = command.FullText ?? string.Empty;
                _currentVersion = command.TargetVersion;
                return true;

            case IncrementalSyncMode.Delta:
            {
                if (_currentVersion == 0 || command.BaseVersion != _currentVersion || !command.Edit.HasValue)
                    return false;

                IncrementalEdit edit = command.Edit.Value;
                if (edit.Start > _currentText.Length || edit.Start + edit.DeleteLength > _currentText.Length)
                    return false;

                string candidate = string.Concat(
                    _currentText.AsSpan(0, edit.Start),
                    edit.InsertedText,
                    _currentText.AsSpan(edit.Start + edit.DeleteLength));

                if (command.ExpectedRawLength.HasValue && candidate.Length != command.ExpectedRawLength.Value)
                    return false;

                if (command.ExpectedFnv1a32.HasValue && Fnv1aHash.Compute32(candidate.AsSpan()) != command.ExpectedFnv1a32.Value)
                    return false;

                nextText = candidate;
                _currentVersion = command.TargetVersion;
                return true;
            }

            case IncrementalSyncMode.Continue:
            case IncrementalSyncMode.Recheck:
            {
                if (_currentVersion == 0 || command.BaseVersion != _currentVersion)
                    return false;

                if (command.ExpectedRawLength.HasValue && _currentText.Length != command.ExpectedRawLength.Value)
                    return false;

                if (command.ExpectedFnv1a32.HasValue && Fnv1aHash.Compute32(_currentText.AsSpan()) != command.ExpectedFnv1a32.Value)
                    return false;

                if (command.Mode == IncrementalSyncMode.Recheck)
                    _currentVersion = command.TargetVersion;

                return true;
            }

            default:
                return false;
        }
    }

    private void ReconcileStructuralChunks(
        string nextText,
        bool profileChanged,
        bool userLexChanged,
        IUserLexicon? userLexicon,
        CancellationToken cancellationToken)
    {
        List<StructuralChunkDescriptor> descriptors = StructuralChunkPartitioner.Partition(
            nextText,
            _pipeline.BreakOptions,
            _pipeline.PreTokenizer,
            cancellationToken);

        var reusablePool = new Dictionary<ChunkMatchKey, Queue<ChunkSlot>>(_chunks.Count);
        var megaStatePool = new List<ChunkSlot>();

        for (int i = 0; i < _chunks.Count; i++)
        {
            ChunkSlot oldSlot = _chunks[i];
            if (oldSlot.MegaState is not null)
                megaStatePool.Add(oldSlot);

            if (!oldSlot.IsAnalyzed || profileChanged)
                continue;

            if (userLexChanged && ShouldInvalidateForUserLexicon(oldSlot, userLexicon))
                continue;

            var key = new ChunkMatchKey(
                oldSlot.Descriptor.ContentHash64,
                oldSlot.Descriptor.RawLength,
                oldSlot.Descriptor.PrevEndedAtHardBreak,
                oldSlot.Descriptor.NextStartsWithListMarker);

            if (!reusablePool.TryGetValue(key, out Queue<ChunkSlot>? queue))
            {
                queue = new Queue<ChunkSlot>(1);
                reusablePool[key] = queue;
            }

            queue.Enqueue(oldSlot);
        }

        var nextChunks = new List<ChunkSlot>(descriptors.Count);
        var preservedOldSet = new HashSet<ChunkSlot>(ReferenceEqualityComparer.Instance);

        for (int i = 0; i < descriptors.Count; i++)
        {
            StructuralChunkDescriptor desc = descriptors[i];
            var key = new ChunkMatchKey(
                desc.ContentHash64,
                desc.RawLength,
                desc.PrevEndedAtHardBreak,
                desc.NextStartsWithListMarker);

            if (reusablePool.TryGetValue(key, out Queue<ChunkSlot>? queue) && queue.Count > 0)
            {
                ChunkSlot reused = queue.Dequeue();
                reused.Descriptor = desc;
                nextChunks.Add(reused);
                preservedOldSet.Add(reused);
                continue;
            }

            string slice = nextText.Substring(desc.RawStart, desc.RawLength);
            var freshSlot = new ChunkSlot(desc, slice);

            if (_pipeline.SupportsMegaParagraphSentenceCaching &&
                desc.RawLength > MegaParagraphProcessor.MegaParagraphThresholdChars)
            {
                ChunkSlot? matchedMega = FindBestOverlappingMegaSlot(desc, megaStatePool, preservedOldSet);
                if (matchedMega is not null)
                    freshSlot.MegaState = matchedMega.MegaState;
            }

            nextChunks.Add(freshSlot);
        }

        for (int i = 0; i < _chunks.Count; i++)
        {
            ChunkSlot oldSlot = _chunks[i];
            if (!preservedOldSet.Contains(oldSlot) && oldSlot.ValidWords.Count > 0)
                _sessionVocabulary.RemoveWords(oldSlot.ValidWords);
        }

        _chunks = nextChunks;
        _currentText = nextText;
    }

    private void InvalidateChunksForContextChange(
        bool profileChanged,
        bool userLexChanged,
        IUserLexicon? userLexicon)
    {
        for (int i = 0; i < _chunks.Count; i++)
        {
            ChunkSlot slot = _chunks[i];
            bool invalidate = profileChanged || (userLexChanged && ShouldInvalidateForUserLexicon(slot, userLexicon));
            if (!invalidate)
                continue;

            if (slot.ValidWords.Count > 0)
            {
                _sessionVocabulary.RemoveWords(slot.ValidWords);
                slot.ValidWords = [];
            }

            slot.IsAnalyzed = false;
            slot.LocalDiagnostics = [];
            slot.UnknownWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            slot.UserAcceptedWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            slot.Warnings = [];
            slot.Statistics = new DocumentStatistics(slot.Descriptor.RawLength, slot.Descriptor.RawLength, 0, 0, 0, 1);
        }
    }

    private void ExecuteSingleChunk(
        ChunkSlot slot,
        AnalysisProfile profile,
        ulong profileHash,
        IUserLexicon? userLexicon,
        ulong userLexStamp,
        ViewportHint? viewport,
        double timeBudgetMs,
        long startTimestamp,
        ITelemetryCollector telemetry,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        if (slot.ValidWords.Count > 0)
        {
            _sessionVocabulary.RemoveWords(slot.ValidWords);
            slot.ValidWords = [];
        }

        if (_pipeline.SupportsMegaParagraphSentenceCaching &&
            (slot.MegaState is not null || slot.RawText.Length > MegaParagraphProcessor.MegaParagraphThresholdChars))
        {
            MegaParagraphOutcome megaOutcome = _megaProcessor.Process(
                slot.RawText,
                slot.Descriptor.RawStart,
                slot.MegaState,
                profile,
                profileHash,
                userLexicon,
                userLexStamp,
                _sessionVocabulary,
                viewport,
                timeBudgetMs,
                startTimestamp,
                telemetry,
                logger,
                cancellationToken);

            slot.MegaState = megaOutcome.State;
            slot.LocalDiagnostics = megaOutcome.LocalArbitratedDiagnostics;
            slot.Statistics = megaOutcome.Statistics;
            slot.ValidWords = [.. megaOutcome.ValidWords];
            slot.UnknownWords = megaOutcome.UnknownWords;
            slot.UserAcceptedWords = megaOutcome.UserAcceptedWords;
            slot.Warnings = megaOutcome.Warnings;
            slot.IsAnalyzed = megaOutcome.IsComplete;
            return;
        }

        var context = new AnalysisExecutionContext(
            new SourceText(slot.RawText),
            profile,
            userLexicon,
            _ruleCatalog,
            telemetry,
            logger,
            isInspectionMode: false,
            cancellationToken)
        {
            ExternalSessionVocabulary = _sessionVocabulary
        };

        _pipeline.Execute(context);

        AnalyzedDocument doc = context.Document;
        doc.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphLayer);

        var validWords = new List<string>();
        var unknownWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var userAcceptedWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int wordCount = 0;

        for (int i = 0; i < doc.Tokens.Count; i++)
        {
            Token tok = doc.Tokens[i];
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

        _sessionVocabulary.AddWords(validWords);

        slot.LocalDiagnostics = context.FinalDiagnostics;
        slot.ValidWords = validWords;
        slot.UnknownWords = unknownWords;
        slot.UserAcceptedWords = userAcceptedWords;
        slot.Warnings = [.. context.Warnings];
        slot.Statistics = new DocumentStatistics(
            doc.SourceText.Length,
            doc.NormalizedText.Length,
            doc.Tokens.Count,
            wordCount,
            doc.Sentences.Count,
            doc.Paragraphs.Count);
        slot.IsAnalyzed = true;
    }

    private (IReadOnlyList<Diagnostic> Diagnostics, DocumentStatistics Statistics, IReadOnlyList<EngineWarning> Warnings, int PendingCount) AssembleGlobalOutput()
    {
        var diagnostics = new List<Diagnostic>();
        var warnings = new List<EngineWarning>();
        int rawChars = 0;
        int normChars = 0;
        int tokens = 0;
        int words = 0;
        int sentences = 0;
        int paragraphs = 0;
        int pendingCount = 0;

        for (int i = 0; i < _chunks.Count; i++)
        {
            ChunkSlot slot = _chunks[i];
            int rawStart = slot.Descriptor.RawStart;

            rawChars += slot.Descriptor.RawLength;
            normChars += slot.Statistics.NormalizedCharacterCount;
            tokens += slot.Statistics.TokenCount;
            words += slot.Statistics.WordCount;
            sentences += slot.Statistics.SentenceCount;
            paragraphs += slot.Statistics.ParagraphCount;

            if (!slot.IsAnalyzed)
                pendingCount++;

            if (slot.Warnings.Count > 0)
                warnings.AddRange(slot.Warnings);

            for (int d = 0; d < slot.LocalDiagnostics.Count; d++)
            {
                Diagnostic shifted = ShiftDiagnostic(slot.LocalDiagnostics[d], rawStart);
                if (diagnostics.Count > 0 && shifted.Span.Start < diagnostics[^1].Span.End)
                    continue;

                diagnostics.Add(shifted);
            }
        }

        var stats = new DocumentStatistics(rawChars, normChars, tokens, words, sentences, paragraphs);
        return (diagnostics, stats, warnings, pendingCount);
    }

    private List<int> CollectDirtyChunkIndicesSorted(ViewportHint? viewport)
    {
        var dirty = new List<int>();
        for (int i = 0; i < _chunks.Count; i++)
        {
            if (!_chunks[i].IsAnalyzed)
                dirty.Add(i);
        }

        if (dirty.Count > 1 && viewport.HasValue)
        {
            ViewportHint hint = viewport.Value;
            dirty.Sort((leftIdx, rightIdx) =>
            {
                int dLeft = ComputeChunkViewportDistance(_chunks[leftIdx].Descriptor, hint);
                int dRight = ComputeChunkViewportDistance(_chunks[rightIdx].Descriptor, hint);
                int cmp = dLeft.CompareTo(dRight);
                return cmp != 0 ? cmp : leftIdx.CompareTo(rightIdx);
            });
        }

        return dirty;
    }

    private static int ComputeChunkViewportDistance(StructuralChunkDescriptor desc, ViewportHint hint)
    {
        int start = desc.RawStart;
        int end = desc.RawEnd;

        if (hint.CaretOffset >= start && hint.CaretOffset <= end)
            return 0;

        if (hint.VisibleEndOffset > hint.VisibleStartOffset &&
            Math.Max(start, hint.VisibleStartOffset) < Math.Min(end, hint.VisibleEndOffset))
        {
            return 1;
        }

        return hint.CaretOffset < start ? start - hint.CaretOffset : hint.CaretOffset - end;
    }

    private static ChunkSlot? FindBestOverlappingMegaSlot(
        StructuralChunkDescriptor newDesc,
        List<ChunkSlot> megaPool,
        HashSet<ChunkSlot> excluded)
    {
        ChunkSlot? best = null;
        int bestOverlap = 0;

        for (int i = 0; i < megaPool.Count; i++)
        {
            ChunkSlot candidate = megaPool[i];
            if (excluded.Contains(candidate) || candidate.MegaState is null)
                continue;

            int overlapStart = Math.Max(newDesc.RawStart, candidate.Descriptor.RawStart);
            int overlapEnd = Math.Min(newDesc.RawEnd, candidate.Descriptor.RawEnd);
            int overlap = overlapEnd - overlapStart;

            if (overlap > bestOverlap)
            {
                bestOverlap = overlap;
                best = candidate;
            }
        }

        return best;
    }

    private static bool ShouldInvalidateForUserLexicon(ChunkSlot slot, IUserLexicon? userLexicon)
    {
        if (userLexicon is null)
            return slot.UserAcceptedWords.Count > 0;

        foreach (string unknown in slot.UnknownWords)
        {
            if (userLexicon.Contains(unknown.AsSpan()))
                return true;
        }

        foreach (string accepted in slot.UserAcceptedWords)
        {
            if (!userLexicon.Contains(accepted.AsSpan()))
                return true;
        }

        return false;
    }

    private IncrementalAnalysisReport BuildResyncReport() =>
        new(
            _currentVersion,
            resyncRequired: true,
            isComplete: false,
            processedChunksCount: 0,
            pendingChunksCount: 0,
            [],
            new DocumentStatistics(0, 0, 0, 0, 0, 0),
            []);

    private sealed class ChunkSlot
    {
        public ChunkSlot(StructuralChunkDescriptor descriptor, string rawText)
        {
            Descriptor = descriptor;
            RawText = rawText;
            Statistics = new DocumentStatistics(descriptor.RawLength, descriptor.RawLength, 0, 0, 0, 1);
        }

        public StructuralChunkDescriptor Descriptor { get; set; }
        public string RawText { get; }
        public bool IsAnalyzed { get; set; }
        public IReadOnlyList<Diagnostic> LocalDiagnostics { get; set; } = [];
        public IReadOnlyList<string> ValidWords { get; set; } = [];
        public IReadOnlySet<string> UnknownWords { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public IReadOnlySet<string> UserAcceptedWords { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public IReadOnlyList<EngineWarning> Warnings { get; set; } = [];
        public DocumentStatistics Statistics { get; set; }
        public MegaParagraphState? MegaState { get; set; }
    }

    private readonly record struct ChunkMatchKey(
        ulong ContentHash64,
        int RawLength,
        bool PrevEndedAtHardBreak,
        bool NextStartsWithListMarker);
}
