namespace Pero.Host.Json.Contracts;

public sealed record HostErrorDto(
    string Code,
    string Description,
    string ErrorType,
    IReadOnlyDictionary<string, string>? Parameters = null);

public sealed record HostWarningDto(
    string Code,
    string Message,
    string? Component = null);

public sealed record HostTextSpanDto(int Start, int Length);

public sealed record HostTextEditDto(HostTextSpanDto Span, string ReplacementText);

public sealed record HostSuggestedFixDto(
    string Kind,
    IReadOnlyList<HostTextEditDto> Edits,
    float Confidence,
    string? DisplayLabelKey = null);

public sealed record HostDiagnosticDto(
    string RuleId,
    string Category,
    string Severity,
    HostTextSpanDto Span,
    string OriginalText,
    IReadOnlyList<HostSuggestedFixDto> Fixes,
    IReadOnlyDictionary<string, string>? MessageArgs = null,
    float Confidence = 1.0f,
    string? SourceAnalyzer = null);

public sealed record HostDocumentStatisticsDto(
    int RawCharacterCount,
    int NormalizedCharacterCount,
    int TokenCount,
    int WordCount,
    int SentenceCount,
    int ParagraphCount);

public sealed record HostTelemetryDto(
    IReadOnlyDictionary<string, double> TimingsMs,
    IReadOnlyDictionary<string, long> Counters);

public sealed record HostRuleDescriptorDto(
    string Id,
    string Category,
    string DefaultSeverity,
    string Scope,
    int ArbitrationPriority,
    bool EnabledByDefault,
    IReadOnlyList<string>? Tags = null);

public sealed record HostLanguageMetadataDto(
    string Code,
    string NativeName,
    IReadOnlyList<string> Capabilities,
    uint EntryCount,
    uint LemmaCount,
    ushort FormatVersion,
    long BigramCount,
    long TrigramCount,
    IReadOnlyList<HostRuleDescriptorDto> Rules);

public sealed record HostInitializeRequestDto(
    bool EnableDebugLogging = false,
    IReadOnlyList<string>? UserLexiconWords = null);

public sealed record HostInitializeResponseDto(
    bool IsSuccess,
    string EngineVersion,
    HostLanguageMetadataDto? Language = null,
    IReadOnlyList<HostWarningDto>? Warnings = null,
    double? InitializationTimeMs = null,
    HostErrorDto? Error = null);

public sealed record HostAnalyzeRequestDto(
    string RequestId,
    string Text,
    string LanguageCode,
    IReadOnlyList<string>? DisabledRules = null,
    IReadOnlyList<string>? DisabledCategories = null,
    IReadOnlyDictionary<string, string>? SeverityOverrides = null,
    IReadOnlyList<string>? SessionIgnoredWords = null,
    IReadOnlyDictionary<string, string>? LanguageOptions = null,
    int? MaxSuggestionsPerDiagnostic = null,
    bool IncludeTelemetry = false);

public sealed record HostAnalyzeResponseDto(
    string RequestId,
    bool IsSuccess,
    IReadOnlyList<HostDiagnosticDto> Diagnostics,
    HostDocumentStatisticsDto? Statistics = null,
    IReadOnlyList<HostWarningDto>? Warnings = null,
    HostTelemetryDto? Telemetry = null,
    double? ProcessingTimeMs = null,
    HostErrorDto? Error = null);

public sealed record HostIncrementalEditDto(
    int Start,
    int DeleteLength,
    string InsertedText);

public sealed record HostViewportHintDto(
    int CaretOffset,
    int VisibleStartOffset,
    int VisibleEndOffset);

public sealed record HostIncrementalAnalyzeRequestDto(
    string RequestId,
    string SessionKey,
    long BaseVersion,
    long TargetVersion,
    string Mode,
    string LanguageCode,
    string? FullText = null,
    HostIncrementalEditDto? Edit = null,
    int? ExpectedRawLength = null,
    uint? ExpectedFnv1a32 = null,
    HostViewportHintDto? Viewport = null,
    IReadOnlyList<string>? DisabledRules = null,
    IReadOnlyList<string>? DisabledCategories = null,
    IReadOnlyDictionary<string, string>? SeverityOverrides = null,
    IReadOnlyList<string>? SessionIgnoredWords = null,
    IReadOnlyDictionary<string, string>? LanguageOptions = null,
    int? MaxSuggestionsPerDiagnostic = null,
    double? TimeBudgetMs = null,
    bool IncludeTelemetry = false);

public sealed record HostIncrementalAnalyzeResponseDto(
    string RequestId,
    bool IsSuccess,
    long AppliedVersion,
    bool ResyncRequired,
    bool IsComplete,
    int ProcessedChunksCount,
    int PendingChunksCount,
    IReadOnlyList<HostDiagnosticDto> Diagnostics,
    HostDocumentStatisticsDto? Statistics = null,
    IReadOnlyList<HostWarningDto>? Warnings = null,
    HostTelemetryDto? Telemetry = null,
    double? ProcessingTimeMs = null,
    HostErrorDto? Error = null);

public sealed record HostInspectRequestDto(
    string RequestId,
    string Text,
    string LanguageCode,
    IReadOnlyList<string>? DisabledRules = null,
    IReadOnlyList<string>? DisabledCategories = null,
    IReadOnlyDictionary<string, string>? SeverityOverrides = null,
    IReadOnlyList<string>? SessionIgnoredWords = null,
    IReadOnlyDictionary<string, string>? LanguageOptions = null,
    int? MaxSuggestionsPerDiagnostic = null);

public sealed record HostOffsetAnchorDto(
    int NormalizedStart,
    int RawStart,
    int NormalizedLength,
    int RawLength);

public sealed record HostFragmentDto(
    string Text,
    string Kind,
    string EntityKind,
    HostTextSpanDto Span);

public sealed record HostTokenDto(
    string Text,
    string NormalizedText,
    string Kind,
    string EntityKind,
    IReadOnlyList<string> Traits,
    HostTextSpanDto Span,
    int DocumentIndex,
    int SentenceIndex);

public sealed record HostSentenceDto(
    int SentenceIndex,
    int ParagraphIndex,
    HostTextSpanDto Span,
    IReadOnlyList<HostTokenDto> Tokens);

public sealed record HostParagraphDto(
    int ParagraphIndex,
    HostTextSpanDto Span,
    IReadOnlyList<HostSentenceDto> Sentences);

public sealed record HostMorphologicalEntryDto(
    string Lemma,
    string Summary,
    string? PartOfSpeech = null,
    string? Case = null,
    string? Gender = null,
    string? Number = null,
    string? Animacy = null,
    string? Aspect = null,
    string? Tense = null,
    string? Person = null,
    IReadOnlyList<string>? Features = null);

public sealed record HostTokenMorphologyDto(
    int DocumentIndex,
    HostMorphologicalEntryDto? Resolved,
    IReadOnlyList<HostMorphologicalEntryDto> Candidates);

public sealed record HostSuppressedDiagnosticDto(
    HostDiagnosticDto Diagnostic,
    string WinningRuleId);

public sealed record HostScoredCandidateTraceDto(
    string Word,
    float TotalEnergy,
    float EditCost,
    float UnigramPrior,
    float BigramContext,
    float TrigramContext,
    float MorphologicalAgreement,
    float SessionBonus,
    float HeuristicConfidence,
    float TrajectoryPenalty = 0f,
    float LexicalFeaturePenalty = 0f);

public sealed record HostSpellCheckTraceDto(
    string Word,
    HostTextSpanDto Span,
    bool SkippedAsClaimed,
    bool SkippedAsNonNative,
    IReadOnlyList<HostScoredCandidateTraceDto> Candidates);

public sealed record HostInspectResponseDto(
    string RequestId,
    bool IsSuccess,
    IReadOnlyList<HostDiagnosticDto> Diagnostics,
    HostDocumentStatisticsDto? Statistics = null,
    IReadOnlyList<HostWarningDto>? Warnings = null,
    HostTelemetryDto? Telemetry = null,
    string? NormalizedText = null,
    bool SourceMapIsIdentity = true,
    IReadOnlyList<HostOffsetAnchorDto>? SourceMapAnchors = null,
    IReadOnlyList<HostFragmentDto>? Fragments = null,
    IReadOnlyList<HostParagraphDto>? Paragraphs = null,
    IReadOnlyList<HostTokenMorphologyDto>? TokenMorphology = null,
    IReadOnlyList<HostSuppressedDiagnosticDto>? SuppressedDiagnostics = null,
    IReadOnlyList<HostSpellCheckTraceDto>? SpellCheckTraces = null,
    double? ProcessingTimeMs = null,
    HostErrorDto? Error = null);

public sealed record HostLookupWordRequestDto(
    string RequestId,
    string LanguageCode,
    string Word,
    bool IncludeParadigm = true);

public sealed record HostParadigmFormDto(
    string Form,
    string Summary,
    string? PartOfSpeech = null,
    string? Case = null,
    string? Gender = null,
    string? Number = null,
    string? Animacy = null,
    string? Aspect = null,
    string? Tense = null,
    string? Person = null,
    IReadOnlyList<string>? Features = null);

public sealed record HostParadigmDto(
    string Lemma,
    IReadOnlyList<HostParadigmFormDto> Forms);

public sealed record HostLookupWordResponseDto(
    string RequestId,
    bool IsSuccess,
    string LanguageCode,
    string QueryWord,
    string NormalizedWord,
    bool IsKnownInUserLexicon,
    IReadOnlyList<HostMorphologicalEntryDto> Entries,
    IReadOnlyList<HostParadigmDto> Paradigms,
    double? ProcessingTimeMs = null,
    HostErrorDto? Error = null);

public sealed record HostCatalogResponseDto(
    bool IsSuccess,
    string EngineVersion,
    IReadOnlyList<string> RegisteredLanguages,
    IReadOnlyList<HostLanguageMetadataDto> Languages,
    HostErrorDto? Error = null);

public sealed record HostUserLexiconRequestDto(
    string RequestId,
    string LanguageCode,
    IReadOnlyList<string> Words,
    string Operation = "ReplaceAll");

public sealed record HostUserLexiconResponseDto(
    string RequestId,
    bool IsSuccess,
    string LanguageCode,
    int WordCount,
    IReadOnlyList<string> Words,
    HostErrorDto? Error = null);
