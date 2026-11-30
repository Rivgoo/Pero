using Pero.Core.Common.Guards;
using Pero.Core.Diagnostics;
using Pero.Core.Identity;
using Pero.Core.Observability;

namespace Pero.Core.Engine;

public enum IncrementalSyncMode
{
    Full = 0,
    Delta = 1,
    Continue = 2,
    Recheck = 3
}

public readonly record struct IncrementalEdit
{
    public IncrementalEdit(int start, int deleteLength, string insertedText)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(deleteLength);
        ArgumentNullException.ThrowIfNull(insertedText);

        Start = start;
        DeleteLength = deleteLength;
        InsertedText = insertedText;
    }

    public int Start { get; }
    public int DeleteLength { get; }
    public string InsertedText { get; }
}

public readonly record struct ViewportHint
{
    public ViewportHint(int caretOffset, int visibleStartOffset, int visibleEndOffset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(caretOffset);
        ArgumentOutOfRangeException.ThrowIfNegative(visibleStartOffset);
        ArgumentOutOfRangeException.ThrowIfLessThan(visibleEndOffset, visibleStartOffset);

        CaretOffset = caretOffset;
        VisibleStartOffset = visibleStartOffset;
        VisibleEndOffset = visibleEndOffset;
    }

    public int CaretOffset { get; }
    public int VisibleStartOffset { get; }
    public int VisibleEndOffset { get; }
}

public sealed record IncrementalAnalysisCommand
{
    public IncrementalAnalysisCommand(
        string sessionKey,
        long baseVersion,
        long targetVersion,
        IncrementalSyncMode mode,
        LanguageCode language,
        string? fullText = null,
        IncrementalEdit? edit = null,
        int? expectedRawLength = null,
        uint? expectedFnv1a32 = null,
        ViewportHint? viewport = null,
        AnalysisProfile? profile = null,
        double timeBudgetMs = 35.0,
        bool collectTelemetry = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionKey);
        Guard.DefinedEnum(mode);

        if (double.IsNaN(timeBudgetMs) || timeBudgetMs <= 0d)
            throw new ArgumentOutOfRangeException(nameof(timeBudgetMs), timeBudgetMs, "Time budget must be strictly positive.");

        if (mode == IncrementalSyncMode.Full && fullText is null)
            throw new ArgumentNullException(nameof(fullText), "Full sync mode requires FullText.");

        if (mode == IncrementalSyncMode.Delta && !edit.HasValue)
            throw new ArgumentNullException(nameof(edit), "Delta sync mode requires Edit.");

        SessionKey = sessionKey;
        BaseVersion = baseVersion;
        TargetVersion = targetVersion;
        Mode = mode;
        Language = language;
        FullText = fullText;
        Edit = edit;
        ExpectedRawLength = expectedRawLength;
        ExpectedFnv1a32 = expectedFnv1a32;
        Viewport = viewport;
        Profile = profile ?? AnalysisProfile.Default;
        TimeBudgetMs = timeBudgetMs;
        CollectTelemetry = collectTelemetry;
    }

    public string SessionKey { get; }
    public long BaseVersion { get; }
    public long TargetVersion { get; }
    public IncrementalSyncMode Mode { get; }
    public LanguageCode Language { get; }
    public string? FullText { get; }
    public IncrementalEdit? Edit { get; }
    public int? ExpectedRawLength { get; }
    public uint? ExpectedFnv1a32 { get; }
    public ViewportHint? Viewport { get; }
    public AnalysisProfile Profile { get; }
    public double TimeBudgetMs { get; }
    public bool CollectTelemetry { get; }
}

public sealed record IncrementalAnalysisReport
{
    public IncrementalAnalysisReport(
        long appliedVersion,
        bool resyncRequired,
        bool isComplete,
        int processedChunksCount,
        int pendingChunksCount,
        IReadOnlyList<Diagnostic> diagnostics,
        DocumentStatistics statistics,
        IReadOnlyList<EngineWarning> warnings,
        TelemetrySnapshot? telemetry = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(statistics);
        ArgumentNullException.ThrowIfNull(warnings);

        AppliedVersion = appliedVersion;
        ResyncRequired = resyncRequired;
        IsComplete = isComplete;
        ProcessedChunksCount = processedChunksCount;
        PendingChunksCount = pendingChunksCount;
        Diagnostics = diagnostics;
        Statistics = statistics;
        Warnings = warnings;
        Telemetry = telemetry;
    }

    public long AppliedVersion { get; }
    public bool ResyncRequired { get; }
    public bool IsComplete { get; }
    public int ProcessedChunksCount { get; }
    public int PendingChunksCount { get; }
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
    public DocumentStatistics Statistics { get; }
    public IReadOnlyList<EngineWarning> Warnings { get; }
    public TelemetrySnapshot? Telemetry { get; }
}
