import type { DiagnosticChannel, UnderlineVariant } from '../config/diagnosticChannels';

export type DiagnosticCategory =
  | 'None'
  | 'Spelling'
  | 'Grammar'
  | 'Punctuation'
  | 'Typography'
  | 'Spacing'
  | 'Style'
  | 'Artifact'
  | 'Consistency';

export type DiagnosticSeverity = 'Info' | 'Warning' | 'Error';

export type FixKind = 'Replace' | 'Insert' | 'Delete' | 'Split' | 'Merge';

export type AnalysisScope = 'Token' | 'Sentence' | 'Paragraph' | 'Document';

export type UserLexiconOperation = 'ReplaceAll' | 'Add' | 'Remove' | 'Clear';

export type EngineLifecycleState = 'sleeping' | 'cold' | 'initializing' | 'ready' | 'error';

export type IncrementalSyncMode = 'Full' | 'Delta' | 'Continue' | 'Recheck';

export interface EngineError {
  readonly code: string;
  readonly description: string;
  readonly errorType: string;
  readonly parameters?: Readonly<Record<string, string>>;
}

export interface EngineWarning {
  readonly code: string;
  readonly message: string;
  readonly component?: string;
}

export interface TextSpan {
  readonly start: number;
  readonly length: number;
}

export interface TextEdit {
  readonly span: TextSpan;
  readonly replacementText: string;
}

export interface SuggestedFix {
  readonly kind: FixKind;
  readonly edits: ReadonlyArray<TextEdit>;
  readonly confidence: number;
  readonly displayLabelKey?: string;
}

export interface Diagnostic {
  readonly ruleId: string;
  readonly category: DiagnosticCategory;
  readonly severity: DiagnosticSeverity;
  readonly span: TextSpan;
  readonly originalText: string;
  readonly fixes: ReadonlyArray<SuggestedFix>;
  readonly messageArgs?: Readonly<Record<string, string>>;
  readonly confidence: number;
  readonly sourceAnalyzer?: string;
}

export type FixVisualTone = 'primary' | 'secondary' | 'destructive';
export type FixIconHint = 'none' | 'delete' | 'space' | 'split' | 'merge' | 'insert';

export interface PresentedFix extends SuggestedFix {
  readonly label: string;
  readonly secondaryHint?: string;
  readonly previewBefore?: string;
  readonly tone: FixVisualTone;
  readonly iconHint: FixIconHint;
}

export interface PresentedDiagnostic extends Diagnostic {
  readonly title: string;
  readonly description: string;
  readonly channel: DiagnosticChannel;
  readonly underlineVariant: UnderlineVariant;
  readonly hydratedFixes: ReadonlyArray<PresentedFix>;
}

export type HydratedFix = PresentedFix;
export type HydratedDiagnostic = PresentedDiagnostic;

export interface DocumentStatistics {
  readonly rawCharacterCount: number;
  readonly normalizedCharacterCount: number;
  readonly tokenCount: number;
  readonly wordCount: number;
  readonly sentenceCount: number;
  readonly paragraphCount: number;
}

export interface TelemetrySnapshot {
  readonly timingsMs: Readonly<Record<string, number>>;
  readonly counters: Readonly<Record<string, number>>;
}

export interface RuleDescriptor {
  readonly id: string;
  readonly category: DiagnosticCategory;
  readonly defaultSeverity: DiagnosticSeverity;
  readonly scope: AnalysisScope;
  readonly arbitrationPriority: number;
  readonly enabledByDefault: boolean;
  readonly tags?: ReadonlyArray<string>;
}

export interface LanguageMetadata {
  readonly code: string;
  readonly nativeName: string;
  readonly capabilities: ReadonlyArray<string>;
  readonly entryCount: number;
  readonly lemmaCount: number;
  readonly formatVersion: number;
  readonly bigramCount: number;
  readonly trigramCount: number;
  readonly rules: ReadonlyArray<RuleDescriptor>;
}

export interface InitializeRequest {
  readonly enableDebugLogging?: boolean;
  readonly userLexiconWords?: ReadonlyArray<string>;
}

export interface InitializeResponse {
  readonly isSuccess: boolean;
  readonly engineVersion: string;
  readonly language?: LanguageMetadata;
  readonly warnings?: ReadonlyArray<EngineWarning>;
  readonly initializationTimeMs?: number;
  readonly error?: EngineError;
}

export interface AnalysisProfileOverrides {
  readonly disabledRules?: ReadonlyArray<string>;
  readonly disabledCategories?: ReadonlyArray<DiagnosticCategory>;
  readonly severityOverrides?: Readonly<Record<string, DiagnosticSeverity>>;
  readonly sessionIgnoredWords?: ReadonlyArray<string>;
  readonly languageOptions?: Readonly<Record<string, string>>;
  readonly maxSuggestionsPerDiagnostic?: number;
}

export interface AnalyzeRequest extends AnalysisProfileOverrides {
  readonly requestId: string;
  readonly text: string;
  readonly languageCode: string;
  readonly includeTelemetry?: boolean;
}

export interface AnalyzeResponse {
  readonly requestId: string;
  readonly isSuccess: boolean;
  readonly diagnostics: ReadonlyArray<Diagnostic>;
  readonly statistics?: DocumentStatistics;
  readonly warnings?: ReadonlyArray<EngineWarning>;
  readonly telemetry?: TelemetrySnapshot;
  readonly processingTimeMs?: number;
  readonly superseded?: boolean;
  readonly error?: EngineError;
}

export interface IncrementalEdit {
  readonly start: number;
  readonly deleteLength: number;
  readonly insertedText: string;
}

export interface ViewportHint {
  readonly caretOffset: number;
  readonly visibleStartOffset: number;
  readonly visibleEndOffset: number;
}

export interface IncrementalAnalyzeRequest extends AnalysisProfileOverrides {
  readonly requestId: string;
  readonly sessionKey: string;
  readonly baseVersion: number;
  readonly targetVersion: number;
  readonly mode: IncrementalSyncMode;
  readonly languageCode: string;
  readonly fullText?: string;
  readonly edit?: IncrementalEdit;
  readonly expectedRawLength?: number;
  readonly expectedFnv1a32?: number;
  readonly viewport?: ViewportHint;
  readonly timeBudgetMs?: number;
  readonly includeTelemetry?: boolean;
}

export interface IncrementalAnalyzeResponse {
  readonly requestId: string;
  readonly isSuccess: boolean;
  readonly appliedVersion: number;
  readonly resyncRequired: boolean;
  readonly isComplete: boolean;
  readonly processedChunksCount: number;
  readonly pendingChunksCount: number;
  readonly diagnostics: ReadonlyArray<Diagnostic>;
  readonly statistics?: DocumentStatistics;
  readonly warnings?: ReadonlyArray<EngineWarning>;
  readonly telemetry?: TelemetrySnapshot;
  readonly processingTimeMs?: number;
  readonly superseded?: boolean;
  readonly error?: EngineError;
}

export interface InspectRequest extends AnalysisProfileOverrides {
  readonly requestId: string;
  readonly text: string;
  readonly languageCode: string;
}

export interface OffsetAnchor {
  readonly normalizedStart: number;
  readonly rawStart: number;
  readonly normalizedLength: number;
  readonly rawLength: number;
}

export interface TextFragment {
  readonly text: string;
  readonly kind: string;
  readonly entityKind: string;
  readonly span: TextSpan;
}

export interface TokenDto {
  readonly text: string;
  readonly normalizedText: string;
  readonly kind: string;
  readonly entityKind: string;
  readonly traits: ReadonlyArray<string>;
  readonly span: TextSpan;
  readonly documentIndex: number;
  readonly sentenceIndex: number;
}

export interface SentenceDto {
  readonly sentenceIndex: number;
  readonly paragraphIndex: number;
  readonly span: TextSpan;
  readonly tokens: ReadonlyArray<TokenDto>;
}

export interface ParagraphDto {
  readonly paragraphIndex: number;
  readonly span: TextSpan;
  readonly sentences: ReadonlyArray<SentenceDto>;
}

export interface MorphologicalEntryDto {
  readonly lemma: string;
  readonly summary: string;
  readonly partOfSpeech?: string;
  readonly case?: string;
  readonly gender?: string;
  readonly number?: string;
  readonly animacy?: string;
  readonly aspect?: string;
  readonly tense?: string;
  readonly person?: string;
  readonly features?: ReadonlyArray<string>;
}

export interface TokenMorphologyDto {
  readonly documentIndex: number;
  readonly resolved?: MorphologicalEntryDto;
  readonly candidates: ReadonlyArray<MorphologicalEntryDto>;
}

export interface SuppressedDiagnosticDto {
  readonly diagnostic: Diagnostic;
  readonly winningRuleId: string;
}

export interface ScoredCandidateTrace {
  readonly word: string;
  readonly totalEnergy: number;
  readonly editCost: number;
  readonly unigramPrior: number;
  readonly bigramContext: number;
  readonly trigramContext: number;
  readonly morphologicalAgreement: number;
  readonly sessionBonus: number;
  readonly heuristicConfidence: number;
}

export interface SpellCheckTrace {
  readonly word: string;
  readonly span: TextSpan;
  readonly skippedAsClaimed: boolean;
  readonly skippedAsNonNative: boolean;
  readonly candidates: ReadonlyArray<ScoredCandidateTrace>;
}

export interface InspectResponse {
  readonly requestId: string;
  readonly isSuccess: boolean;
  readonly diagnostics: ReadonlyArray<Diagnostic>;
  readonly statistics?: DocumentStatistics;
  readonly warnings?: ReadonlyArray<EngineWarning>;
  readonly telemetry?: TelemetrySnapshot;
  readonly normalizedText?: string;
  readonly sourceMapIsIdentity: boolean;
  readonly sourceMapAnchors?: ReadonlyArray<OffsetAnchor>;
  readonly fragments?: ReadonlyArray<TextFragment>;
  readonly paragraphs?: ReadonlyArray<ParagraphDto>;
  readonly tokenMorphology?: ReadonlyArray<TokenMorphologyDto>;
  readonly suppressedDiagnostics?: ReadonlyArray<SuppressedDiagnosticDto>;
  readonly spellCheckTraces?: ReadonlyArray<SpellCheckTrace>;
  readonly processingTimeMs?: number;
  readonly error?: EngineError;
}

export interface LookupWordRequest {
  readonly requestId: string;
  readonly languageCode: string;
  readonly word: string;
  readonly includeParadigm?: boolean;
}

export interface ParadigmFormDto {
  readonly form: string;
  readonly summary: string;
  readonly partOfSpeech?: string;
  readonly case?: string;
  readonly gender?: string;
  readonly number?: string;
  readonly animacy?: string;
  readonly aspect?: string;
  readonly tense?: string;
  readonly person?: string;
  readonly features?: ReadonlyArray<string>;
}

export interface ParadigmDto {
  readonly lemma: string;
  readonly forms: ReadonlyArray<ParadigmFormDto>;
}

export interface LookupWordResponse {
  readonly requestId: string;
  readonly isSuccess: boolean;
  readonly languageCode: string;
  readonly queryWord: string;
  readonly normalizedWord: string;
  readonly isKnownInUserLexicon: boolean;
  readonly entries: ReadonlyArray<MorphologicalEntryDto>;
  readonly paradigms: ReadonlyArray<ParadigmDto>;
  readonly processingTimeMs?: number;
  readonly error?: EngineError;
}

export interface CatalogResponse {
  readonly isSuccess: boolean;
  readonly engineVersion: string;
  readonly registeredLanguages: ReadonlyArray<string>;
  readonly languages: ReadonlyArray<LanguageMetadata>;
  readonly error?: EngineError;
}

export interface UserLexiconRequest {
  readonly requestId: string;
  readonly languageCode: string;
  readonly words: ReadonlyArray<string>;
  readonly operation?: UserLexiconOperation;
}

export interface UserLexiconResponse {
  readonly requestId: string;
  readonly isSuccess: boolean;
  readonly languageCode: string;
  readonly wordCount: number;
  readonly words: ReadonlyArray<string>;
  readonly error?: EngineError;
}

export interface EngineStatusResponse {
  readonly state: EngineLifecycleState;
  readonly hasOffscreenDocument: boolean;
  readonly engineVersion?: string;
  readonly initializationTimeMs?: number;
  readonly appliedLexiconRevision?: number;
  readonly inFlightRequests?: number;
  readonly lastError?: string;
}
