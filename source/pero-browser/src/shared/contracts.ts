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

export interface HydratedFix extends SuggestedFix {
  readonly label: string;
}

export interface HydratedDiagnostic extends Diagnostic {
  readonly title: string;
  readonly description: string;
  readonly hydratedFixes: ReadonlyArray<HydratedFix>;
}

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

export interface AnalyzeRequest {
  readonly requestId: string;
  readonly text: string;
  readonly languageCode: string;
  readonly disabledRules?: ReadonlyArray<string>;
  readonly disabledCategories?: ReadonlyArray<string>;
  readonly severityOverrides?: Readonly<Record<string, string>>;
  readonly sessionIgnoredWords?: ReadonlyArray<string>;
  readonly languageOptions?: Readonly<Record<string, string>>;
  readonly maxSuggestionsPerDiagnostic?: number;
  readonly includeTelemetry?: boolean;
  readonly debug?: boolean;
}

export interface AnalyzeResponse {
  readonly requestId: string;
  readonly isSuccess: boolean;
  readonly diagnostics: ReadonlyArray<Diagnostic>;
  readonly statistics?: DocumentStatistics;
  readonly warnings?: ReadonlyArray<EngineWarning>;
  readonly telemetry?: TelemetrySnapshot;
  readonly processingTimeMs?: number;
  readonly error?: EngineError;
}

export interface InspectRequest {
  readonly requestId: string;
  readonly text: string;
  readonly languageCode: string;
  readonly disabledRules?: ReadonlyArray<string>;
  readonly disabledCategories?: ReadonlyArray<string>;
  readonly severityOverrides?: Readonly<Record<string, string>>;
  readonly sessionIgnoredWords?: ReadonlyArray<string>;
  readonly languageOptions?: Readonly<Record<string, string>>;
  readonly maxSuggestionsPerDiagnostic?: number;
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
