import type {
  AnalyzeRequest,
  IncrementalAnalyzeRequest,
  InspectRequest,
  LookupWordRequest,
  UserLexiconRequest
} from './engine.contracts';

export type MessageTarget = 'background' | 'offscreen' | 'content';

export const MessageTypes = {
  Ping: 'OFFSCREEN_PING',

  EngineAnalyze: 'ENGINE_ANALYZE',
  EngineAnalyzeIncremental: 'ENGINE_ANALYZE_INCREMENTAL',
  EngineInspect: 'ENGINE_INSPECT',
  EngineLookupWord: 'ENGINE_LOOKUP_WORD',
  EngineGetCatalog: 'ENGINE_GET_CATALOG',
  EngineUpdateUserLexicon: 'ENGINE_UPDATE_USER_LEXICON',
  EngineGetStatus: 'ENGINE_GET_STATUS',
  EngineRestartWorker: 'ENGINE_RESTART_WORKER',

  TabGetPageState: 'TAB_GET_PAGE_STATE',
  TabRestoreMutedFields: 'TAB_RESTORE_MUTED_FIELDS'
} as const;

export type MessageType = (typeof MessageTypes)[keyof typeof MessageTypes];

export interface EngineAnalyzeEnvelope extends AnalyzeRequest {
  readonly sessionKey?: string;
  readonly sequence?: number;
}

export interface EngineAnalyzeIncrementalEnvelope extends IncrementalAnalyzeRequest {
  readonly sequence?: number;
}

export interface EngineUserLexiconEnvelope extends UserLexiconRequest {
  readonly revision?: number;
}

export interface TabPageStateResponse {
  readonly hostname: string;
  readonly isActive: boolean;
  readonly activeFieldCount: number;
  readonly sessionMutedFieldCount: number;
  readonly persistedMutedFieldCount: number;
  readonly activeErrorCount: number;
}

export interface PingOffscreenMessage {
  readonly target: 'offscreen';
  readonly type: typeof MessageTypes.Ping;
}

export interface EngineAnalyzeMessage<TTarget extends 'background' | 'offscreen'> {
  readonly target: TTarget;
  readonly type: typeof MessageTypes.EngineAnalyze;
  readonly payload: EngineAnalyzeEnvelope;
}

export interface EngineAnalyzeIncrementalMessage<TTarget extends 'background' | 'offscreen'> {
  readonly target: TTarget;
  readonly type: typeof MessageTypes.EngineAnalyzeIncremental;
  readonly payload: EngineAnalyzeIncrementalEnvelope;
}

export interface EngineInspectMessage<TTarget extends 'background' | 'offscreen'> {
  readonly target: TTarget;
  readonly type: typeof MessageTypes.EngineInspect;
  readonly payload: InspectRequest;
}

export interface EngineLookupWordMessage<TTarget extends 'background' | 'offscreen'> {
  readonly target: TTarget;
  readonly type: typeof MessageTypes.EngineLookupWord;
  readonly payload: LookupWordRequest;
}

export interface EngineGetCatalogMessage<TTarget extends 'background' | 'offscreen'> {
  readonly target: TTarget;
  readonly type: typeof MessageTypes.EngineGetCatalog;
}

export interface EngineUpdateUserLexiconMessage<TTarget extends 'background' | 'offscreen'> {
  readonly target: TTarget;
  readonly type: typeof MessageTypes.EngineUpdateUserLexicon;
  readonly payload: EngineUserLexiconEnvelope;
}

export interface EngineGetStatusMessage<TTarget extends 'background' | 'offscreen'> {
  readonly target: TTarget;
  readonly type: typeof MessageTypes.EngineGetStatus;
}

export interface EngineRestartWorkerMessage {
  readonly target: 'background';
  readonly type: typeof MessageTypes.EngineRestartWorker;
}

export interface TabGetPageStateMessage {
  readonly target: 'content';
  readonly type: typeof MessageTypes.TabGetPageState;
}

export interface TabRestoreMutedFieldsMessage {
  readonly target: 'content';
  readonly type: typeof MessageTypes.TabRestoreMutedFields;
}

export type BackgroundRoutedMessage =
  | EngineAnalyzeMessage<'background'>
  | EngineAnalyzeIncrementalMessage<'background'>
  | EngineInspectMessage<'background'>
  | EngineLookupWordMessage<'background'>
  | EngineGetCatalogMessage<'background'>
  | EngineUpdateUserLexiconMessage<'background'>
  | EngineGetStatusMessage<'background'>
  | EngineRestartWorkerMessage;

export type OffscreenWorkerMessage =
  | EngineAnalyzeMessage<'offscreen'>
  | EngineAnalyzeIncrementalMessage<'offscreen'>
  | EngineInspectMessage<'offscreen'>
  | EngineLookupWordMessage<'offscreen'>
  | EngineGetCatalogMessage<'offscreen'>
  | EngineUpdateUserLexiconMessage<'offscreen'>
  | EngineGetStatusMessage<'offscreen'>;

export type ContentTabMessage =
  | TabGetPageStateMessage
  | TabRestoreMutedFieldsMessage;

export type ExtensionMessage =
  | PingOffscreenMessage
  | BackgroundRoutedMessage
  | OffscreenWorkerMessage
  | ContentTabMessage;

export interface MessageResponse<T> {
  readonly success: boolean;
  readonly data?: T;
  readonly error?: string;
}

const BACKGROUND_TYPES = new Set<string>([
  MessageTypes.EngineAnalyze,
  MessageTypes.EngineAnalyzeIncremental,
  MessageTypes.EngineInspect,
  MessageTypes.EngineLookupWord,
  MessageTypes.EngineGetCatalog,
  MessageTypes.EngineUpdateUserLexicon,
  MessageTypes.EngineGetStatus,
  MessageTypes.EngineRestartWorker
]);

const OFFSCREEN_TYPES = new Set<string>([
  MessageTypes.EngineAnalyze,
  MessageTypes.EngineAnalyzeIncremental,
  MessageTypes.EngineInspect,
  MessageTypes.EngineLookupWord,
  MessageTypes.EngineGetCatalog,
  MessageTypes.EngineUpdateUserLexicon,
  MessageTypes.EngineGetStatus
]);

const CONTENT_TYPES = new Set<string>([
  MessageTypes.TabGetPageState,
  MessageTypes.TabRestoreMutedFields
]);

function isRoutedRecord(msg: unknown): msg is { readonly target: unknown; readonly type: unknown } {
  return (
    typeof msg === 'object' &&
    msg !== null &&
    'target' in msg &&
    'type' in msg
  );
}

export function isPingMessage(msg: unknown): msg is PingOffscreenMessage {
  return (
    isRoutedRecord(msg) &&
    msg.target === 'offscreen' &&
    msg.type === MessageTypes.Ping
  );
}

export function isBackgroundRoutedMessage(msg: unknown): msg is BackgroundRoutedMessage {
  return (
    isRoutedRecord(msg) &&
    msg.target === 'background' &&
    typeof msg.type === 'string' &&
    BACKGROUND_TYPES.has(msg.type)
  );
}

export function isOffscreenMessage(msg: unknown): msg is OffscreenWorkerMessage {
  return (
    isRoutedRecord(msg) &&
    msg.target === 'offscreen' &&
    typeof msg.type === 'string' &&
    OFFSCREEN_TYPES.has(msg.type)
  );
}

export function isContentTabMessage(msg: unknown): msg is ContentTabMessage {
  return (
    isRoutedRecord(msg) &&
    msg.target === 'content' &&
    typeof msg.type === 'string' &&
    CONTENT_TYPES.has(msg.type)
  );
}
