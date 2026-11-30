using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Core.Observability;
using Pero.Core.Text;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Incremental;
using Pero.Engine.Observability;
using Pero.Engine.Pipeline;

namespace Pero.Engine.Runtime;

public sealed record LanguageRuntimeOptions<TTag>(
    LanguageMetadata Metadata,
    IReadOnlyDictionary<RuleId, RuleDescriptor> RuleCatalog,
    CompiledPipeline Pipeline,
    CompositeLexicon<TTag> Lexicon,
    IReadOnlyList<EngineWarning>? InitializationWarnings = null,
    Func<string, string>? WordNormalizer = null,
    Action? DisposeAction = null)
    where TTag : MorphologicalTag;

/// <summary>
/// Reusable, thread-safe <see cref="ILanguageRuntime"/> execution engine parameterized by a compiled language pack.
/// </summary>
public sealed class LanguageRuntime<TTag> : ILanguageRuntime where TTag : MorphologicalTag
{
    private readonly CompiledPipeline _pipeline;
    private readonly CompositeLexicon<TTag> _lexicon;
    private readonly IncrementalSessionStore _incrementalSessions;
    private readonly Func<string, string> _wordNormalizer;
    private readonly Action? _disposeAction;
    private int _disposed;

    public LanguageRuntime(LanguageRuntimeOptions<TTag> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Metadata);
        ArgumentNullException.ThrowIfNull(options.RuleCatalog);
        ArgumentNullException.ThrowIfNull(options.Pipeline);
        ArgumentNullException.ThrowIfNull(options.Lexicon);

        Metadata = options.Metadata;
        RuleCatalog = options.RuleCatalog;
        _pipeline = options.Pipeline;
        _lexicon = options.Lexicon;
        _incrementalSessions = new IncrementalSessionStore(_pipeline, RuleCatalog);
        InitializationWarnings = options.InitializationWarnings ?? [];
        _wordNormalizer = options.WordNormalizer ?? DefaultWordNormalizer;
        _disposeAction = options.DisposeAction;
    }

    public LanguageMetadata Metadata { get; }
    public IReadOnlyDictionary<RuleId, RuleDescriptor> RuleCatalog { get; }
    public IReadOnlyList<EngineWarning> InitializationWarnings { get; }

    public Result<AnalysisReport> ExecuteAnalysis(
        AnalysisCommand command,
        IUserLexicon? userLexicon,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(logger);

        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.LanguageNotInitialized(Metadata.Code.Value);

        ITelemetryCollector telemetry = command.CollectTelemetry
            ? new TelemetryCollector()
            : NullTelemetryCollector.Instance;

        var context = new AnalysisExecutionContext(
            new SourceText(command.Text),
            command.Profile,
            userLexicon,
            RuleCatalog,
            telemetry,
            logger,
            isInspectionMode: false,
            cancellationToken);

        try
        {
            _pipeline.Execute(context);
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }

        AnalysisReport report = BuildAnalysisReport(context, command.CollectTelemetry ? telemetry.CreateSnapshot() : null);
        return Result<AnalysisReport>.Ok(report);
    }

    public Result<IncrementalAnalysisReport> ExecuteIncrementalAnalysis(
        IncrementalAnalysisCommand command,
        IUserLexicon? userLexicon,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(logger);

        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.LanguageNotInitialized(Metadata.Code.Value);

        IncrementalDocumentSession? session = command.Mode == IncrementalSyncMode.Full
            ? _incrementalSessions.GetOrCreate(command.SessionKey)
            : _incrementalSessions.TryGet(command.SessionKey);

        if (session is null)
        {
            return Result<IncrementalAnalysisReport>.Ok(new IncrementalAnalysisReport(
                appliedVersion: 0,
                resyncRequired: true,
                isComplete: false,
                processedChunksCount: 0,
                pendingChunksCount: 0,
                [],
                new DocumentStatistics(0, 0, 0, 0, 0, 0),
                []));
        }

        try
        {
            IncrementalAnalysisReport report = session.Execute(command, userLexicon, logger, cancellationToken);
            return Result<IncrementalAnalysisReport>.Ok(report);
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
    }

    public Result<InspectionReport> ExecuteInspection(
        InspectionCommand command,
        IUserLexicon? userLexicon,
        IPeroLogger logger,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(logger);

        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.LanguageNotInitialized(Metadata.Code.Value);

        var telemetry = new TelemetryCollector();
        var context = new AnalysisExecutionContext(
            new SourceText(command.Text),
            command.Profile,
            userLexicon,
            RuleCatalog,
            telemetry,
            logger,
            isInspectionMode: true,
            cancellationToken);

        try
        {
            _pipeline.Execute(context);
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }

        AnalysisReport analysisReport = BuildAnalysisReport(context, telemetry.CreateSnapshot());
        AnalyzedDocument document = context.Document;

        var inspectionReport = new InspectionReport(
            analysisReport,
            document.NormalizedText,
            document.SourceMap.IsIdentity,
            document.SourceMap.Anchors,
            context.Fragments,
            document.Paragraphs,
            ExtractTokenMorphology(document),
            context.SuppressedDiagnostics,
            context.SpellCheckTraces);

        return Result<InspectionReport>.Ok(inspectionReport);
    }

    public Result<MorphologyLookupReport> LookupWord(string word)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.LanguageNotInitialized(Metadata.Code.Value);

        if (string.IsNullOrWhiteSpace(word))
            return Error.Validation("Lexicon.EmptyWord", "Lookup word cannot be empty or whitespace.");

        string trimmed = word.Trim();
        string normalized = _wordNormalizer(trimmed);
        IReadOnlyList<MorphologicalEntry> entries = _lexicon.Analyze(normalized);

        if (entries.Count == 0)
            return EngineErrors.WordNotFound(trimmed, Metadata.Code.Value);

        var report = new MorphologyLookupReport(
            Metadata.Code,
            trimmed,
            normalized,
            IsKnownInUserLexicon: false,
            entries);

        return Result<MorphologyLookupReport>.Ok(report);
    }

    public Result<ParadigmReport> GenerateParadigm(string lemma)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.LanguageNotInitialized(Metadata.Code.Value);

        if (string.IsNullOrWhiteSpace(lemma))
            return Error.Validation("Lexicon.EmptyLemma", "Lookup lemma cannot be empty or whitespace.");

        string trimmed = lemma.Trim();
        string normalized = _wordNormalizer(trimmed);
        IReadOnlyList<WordForm<TTag>> forms = _lexicon.GetAllForms(normalized);

        if (forms.Count == 0)
            return EngineErrors.LemmaNotFound(trimmed, Metadata.Code.Value);

        var mapped = new ParadigmFormEntry[forms.Count];
        for (int i = 0; i < forms.Count; i++)
            mapped[i] = new ParadigmFormEntry(forms[i].Form, forms[i].Tag);

        return Result<ParadigmReport>.Ok(new ParadigmReport(Metadata.Code, normalized, mapped));
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _incrementalSessions.Clear();
        _lexicon.ClearCaches();
        _disposeAction?.Invoke();
    }

    private static string DefaultWordNormalizer(string word) =>
        word.Trim().ToLowerInvariant();

    private static AnalysisReport BuildAnalysisReport(AnalysisExecutionContext context, TelemetrySnapshot? snapshot)
    {
        AnalyzedDocument document = context.Document;
        DocumentStatistics stats = ComputeStatistics(document);

        return new AnalysisReport(
            context.FinalDiagnostics,
            stats,
            context.Warnings,
            snapshot);
    }

    private static DocumentStatistics ComputeStatistics(AnalyzedDocument document)
    {
        int wordCount = 0;
        IReadOnlyList<Token> tokens = document.Tokens;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == TokenKind.Word)
                wordCount++;
        }

        return new DocumentStatistics(
            document.SourceText.Length,
            document.NormalizedText.Length,
            tokens.Count,
            wordCount,
            document.Sentences.Count,
            document.Paragraphs.Count);
    }

    private static IReadOnlyList<InspectedTokenMorphology> ExtractTokenMorphology(AnalyzedDocument document)
    {
        if (!document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphLayer))
            return [];

        var inspected = new List<InspectedTokenMorphology>();
        IReadOnlyList<Token> tokens = document.Tokens;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token token = tokens[i];
            if (token.Kind != TokenKind.Word)
                continue;

            int docIdx = token.DocumentIndex;
            MorphologicalEntry? resolved = morphLayer.GetResolved(docIdx);
            IReadOnlyList<MorphologicalEntry> candidates = morphLayer.GetCandidates(docIdx);
            inspected.Add(new InspectedTokenMorphology(docIdx, resolved, candidates));
        }

        return inspected;
    }
}
