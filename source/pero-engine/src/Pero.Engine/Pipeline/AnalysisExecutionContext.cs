using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Engine.Pipeline;

/// <summary>
/// Thread-confined mutable execution state flowing through all stages of a single <see cref="CompiledPipeline"/> run.
/// </summary>
internal sealed class AnalysisExecutionContext : IPipelineContext
{
    private readonly DiagnosticCollector _collector;
    private readonly List<EngineWarning> _warnings = [];
    private readonly List<SpellCheckTrace> _spellCheckTraces = [];

    public AnalysisExecutionContext(
        SourceText sourceText,
        AnalysisProfile profile,
        IUserLexicon? userLexicon,
        IReadOnlyDictionary<RuleId, RuleDescriptor> ruleCatalog,
        ITelemetryCollector telemetry,
        IPeroLogger logger,
        bool isInspectionMode,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(ruleCatalog);
        ArgumentNullException.ThrowIfNull(telemetry);
        ArgumentNullException.ThrowIfNull(logger);

        SourceText = sourceText;
        NormalizedText = sourceText.Value;
        SourceMap = SourceMap.Identity(sourceText.Length);
        Profile = profile;
        UserLexicon = userLexicon;
        RuleCatalog = ruleCatalog;
        Telemetry = telemetry;
        Logger = logger;
        IsInspectionMode = isInspectionMode;
        CancellationToken = cancellationToken;

        _collector = new DiagnosticCollector(profile, ruleCatalog, cancellationToken);
    }

    public SourceText SourceText { get; }
    public string NormalizedText { get; set; }
    public SourceMap SourceMap { get; set; }
    public IReadOnlyList<TextFragment> Fragments { get; set; } = [];
    public IReadOnlyList<Token> Tokens { get; set; } = [];
    public AnalyzedDocument? NullableDocument { get; set; }

    public AnalyzedDocument Document => NullableDocument
        ?? throw new InvalidOperationException("AnalyzedDocument has not been constructed by DocumentStructureStage yet.");

    public AnalysisProfile Profile { get; }
    public IUserLexicon? UserLexicon { get; }
    public IReadOnlyDictionary<RuleId, RuleDescriptor> RuleCatalog { get; }
    public ITelemetryCollector Telemetry { get; }
    public IPeroLogger Logger { get; }
    public CancellationToken CancellationToken { get; }
    public bool IsInspectionMode { get; }
    public IDiagnosticCollector Collector => _collector;
    public IReadOnlyList<Diagnostic> RawDiagnostics => _collector.RawDiagnostics;
    public IReadOnlyList<Diagnostic> FinalDiagnostics { get; set; } = [];
    public IReadOnlyList<SuppressedDiagnostic> SuppressedDiagnostics { get; set; } = [];
    public IReadOnlyList<SpellCheckTrace> SpellCheckTraces => _spellCheckTraces;
    public IReadOnlyList<EngineWarning> Warnings => _warnings;

    internal ISentenceScopeMaskLayer? SentenceScopeMask { get; init; }
    internal bool SuppressParagraphAnalyzers { get; init; }
    internal ISessionVocabularyLayer? ExternalSessionVocabulary { get; init; }

    public bool ShouldAnalyzeSentence(int sentenceIndex) =>
        SentenceScopeMask is null || SentenceScopeMask.ShouldAnalyzeSentence(sentenceIndex);

    public bool ShouldAnalyzeParagraph(int paragraphIndex) =>
        !SuppressParagraphAnalyzers;

    public void AddWarning(EngineWarning warning)
    {
        ArgumentNullException.ThrowIfNull(warning);
        _warnings.Add(warning);
    }

    public void RecordSpellCheckTrace(SpellCheckTrace trace)
    {
        ArgumentNullException.ThrowIfNull(trace);

        if (IsInspectionMode)
            _spellCheckTraces.Add(trace);
    }

    public void PublishClaimLayer()
    {
        if (NullableDocument is not null)
            NullableDocument.Annotations.SetLayer<IArtifactClaimLayer>(_collector.CreateClaimLayerSnapshot());
    }
}
