import {
  AnalyzeRequest,
  InspectRequest,
  LookupWordRequest,
  UserLexiconRequest
} from './contracts';

export const MessageTypes = {
  Ping: 'PING',
  AnalyzeRequest: 'ANALYZE_REQUEST',
  OffscreenAnalyze: 'OFFSCREEN_ANALYZE',
  InspectRequest: 'INSPECT_REQUEST',
  OffscreenInspect: 'OFFSCREEN_INSPECT',
  LookupWordRequest: 'LOOKUP_WORD_REQUEST',
  OffscreenLookupWord: 'OFFSCREEN_LOOKUP_WORD',
  GetCatalogRequest: 'GET_CATALOG_REQUEST',
  OffscreenGetCatalog: 'OFFSCREEN_GET_CATALOG',
  UpdateUserLexiconRequest: 'UPDATE_USER_LEXICON_REQUEST',
  OffscreenUpdateUserLexicon: 'OFFSCREEN_UPDATE_USER_LEXICON'
} as const;

export type MessageType = typeof MessageTypes[keyof typeof MessageTypes];

export interface BaseMessage {
  readonly type: MessageType;
}

export interface PingMessage extends BaseMessage {
  readonly type: typeof MessageTypes.Ping;
}

export interface AnalyzeRequestMessage extends BaseMessage {
  readonly type: typeof MessageTypes.AnalyzeRequest;
  readonly payload: AnalyzeRequest;
}

export interface OffscreenAnalyzeMessage extends BaseMessage {
  readonly type: typeof MessageTypes.OffscreenAnalyze;
  readonly payload: AnalyzeRequest;
}

export interface InspectRequestMessage extends BaseMessage {
  readonly type: typeof MessageTypes.InspectRequest;
  readonly payload: InspectRequest;
}

export interface OffscreenInspectMessage extends BaseMessage {
  readonly type: typeof MessageTypes.OffscreenInspect;
  readonly payload: InspectRequest;
}

export interface LookupWordRequestMessage extends BaseMessage {
  readonly type: typeof MessageTypes.LookupWordRequest;
  readonly payload: LookupWordRequest;
}

export interface OffscreenLookupWordMessage extends BaseMessage {
  readonly type: typeof MessageTypes.OffscreenLookupWord;
  readonly payload: LookupWordRequest;
}

export interface GetCatalogRequestMessage extends BaseMessage {
  readonly type: typeof MessageTypes.GetCatalogRequest;
}

export interface OffscreenGetCatalogMessage extends BaseMessage {
  readonly type: typeof MessageTypes.OffscreenGetCatalog;
}

export interface UpdateUserLexiconRequestMessage extends BaseMessage {
  readonly type: typeof MessageTypes.UpdateUserLexiconRequest;
  readonly payload: UserLexiconRequest;
}

export interface OffscreenUpdateUserLexiconMessage extends BaseMessage {
  readonly type: typeof MessageTypes.OffscreenUpdateUserLexicon;
  readonly payload: UserLexiconRequest;
}

export type ExtensionMessage =
  | PingMessage
  | AnalyzeRequestMessage
  | OffscreenAnalyzeMessage
  | InspectRequestMessage
  | OffscreenInspectMessage
  | LookupWordRequestMessage
  | OffscreenLookupWordMessage
  | GetCatalogRequestMessage
  | OffscreenGetCatalogMessage
  | UpdateUserLexiconRequestMessage
  | OffscreenUpdateUserLexiconMessage;

export interface MessageResponse<T> {
  readonly success: boolean;
  readonly data?: T;
  readonly error?: string;
}

export const BackgroundToOffscreenMap = {
  [MessageTypes.AnalyzeRequest]: MessageTypes.OffscreenAnalyze,
  [MessageTypes.InspectRequest]: MessageTypes.OffscreenInspect,
  [MessageTypes.LookupWordRequest]: MessageTypes.OffscreenLookupWord,
  [MessageTypes.GetCatalogRequest]: MessageTypes.OffscreenGetCatalog,
  [MessageTypes.UpdateUserLexiconRequest]: MessageTypes.OffscreenUpdateUserLexicon
} as const;

export type BackgroundRoutedType = keyof typeof BackgroundToOffscreenMap;

export function isBackgroundRoutedMessage(msg: unknown): msg is ExtensionMessage & { readonly type: BackgroundRoutedType } {
  return (
    typeof msg === 'object' &&
    msg !== null &&
    'type' in msg &&
    (msg as BaseMessage).type in BackgroundToOffscreenMap
  );
}

export function isOffscreenMessage(msg: unknown): msg is
  | OffscreenAnalyzeMessage
  | OffscreenInspectMessage
  | OffscreenLookupWordMessage
  | OffscreenGetCatalogMessage
  | OffscreenUpdateUserLexiconMessage {
  if (typeof msg !== 'object' || msg === null || !('type' in msg)) {
    return false;
  }

  const type = (msg as BaseMessage).type;
  return (
    type === MessageTypes.OffscreenAnalyze ||
    type === MessageTypes.OffscreenInspect ||
    type === MessageTypes.OffscreenLookupWord ||
    type === MessageTypes.OffscreenGetCatalog ||
    type === MessageTypes.OffscreenUpdateUserLexicon
  );
}
