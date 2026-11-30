import {
  sanitizePreferences,
  sanitizeUserLexicon,
  storageRepository
} from '../core/services/StorageRepository';
import { WasmLoader } from '../core/services/WasmLoader';
import { StorageKeys } from '../shared/config/constants';
import {
  isOffscreenMessage,
  isPingMessage,
  MessageTypes,
  type MessageResponse,
  type OffscreenWorkerMessage
} from '../shared/contracts/messages.contracts';
import { RequestScheduler } from './RequestScheduler';

const wasmLoader = WasmLoader.getInstance();
const scheduler = new RequestScheduler();
let pendingLexiconSync: Promise<void> | null = null;

wasmLoader.initialize().catch((error: unknown) => {
  console.error('Pero Offscreen: Pre-warm initialization failed:', error);
});

storageRepository.subscribe((changes) => {
  const prefChange = changes[StorageKeys.Preferences];
  if (prefChange?.newValue !== undefined) {
    const nextPrefs = sanitizePreferences(prefChange.newValue);
    wasmLoader.setDebugLogging(nextPrefs.debugMode);
  }

  const lexiconChange = changes[StorageKeys.UserLexicon];
  if (lexiconChange?.newValue !== undefined) {
    const nextLexicon = sanitizeUserLexicon(lexiconChange.newValue);
    if (wasmLoader.getStatus().state === 'ready') {
      wasmLoader.syncUserLexiconRevision(nextLexicon.revision, nextLexicon.words);
    } else {
      pendingLexiconSync = wasmLoader
        .initialize()
        .then((initRes) => {
          if (!initRes.isSuccess) return;
          wasmLoader.syncUserLexiconRevision(nextLexicon.revision, nextLexicon.words);
        })
        .catch((error: unknown) => {
          console.error('Pero Offscreen: Lexicon sync failed:', error);
        })
        .finally(() => {
          pendingLexiconSync = null;
        });
    }
  }
});

chrome.runtime.onMessage.addListener((message: unknown, _sender, sendResponse) => {
  if (isPingMessage(message)) {
    sendResponse({ success: true } as MessageResponse<void>);
    return false;
  }

  if (isOffscreenMessage(message)) {
    if (
      message.type === MessageTypes.EngineAnalyze ||
      message.type === MessageTypes.EngineAnalyzeIncremental
    ) {
      scheduler.register(message.payload.sessionKey, message.payload.sequence);
    }
    void handleOffscreenMessage(message, sendResponse);
    return true;
  }

  return false;
});

async function handleOffscreenMessage(
  message: OffscreenWorkerMessage,
  sendResponse: (response: MessageResponse<unknown>) => void
): Promise<void> {
  try {
    if (message.type === MessageTypes.EngineGetStatus) {
      sendResponse({ success: true, data: wasmLoader.getStatus() });
      return;
    }

    const initRes = await wasmLoader.initialize();
    if (!initRes.isSuccess) {
      sendResponse({
        success: false,
        error: initRes.error?.description ?? 'WASM Engine failed to initialize.'
      });
      return;
    }

    if (pendingLexiconSync) {
      await pendingLexiconSync;
    }

    switch (message.type) {
      case MessageTypes.EngineAnalyze: {
        if (scheduler.isSuperseded(message.payload.sessionKey, message.payload.sequence)) {
          sendResponse({
            success: true,
            data: {
              requestId: message.payload.requestId,
              isSuccess: true,
              diagnostics: [],
              superseded: true
            }
          });
          return;
        }
        sendResponse({ success: true, data: wasmLoader.analyze(message.payload) });
        break;
      }

      case MessageTypes.EngineAnalyzeIncremental: {
        if (scheduler.isSuperseded(message.payload.sessionKey, message.payload.sequence)) {
          sendResponse({
            success: true,
            data: {
              requestId: message.payload.requestId,
              isSuccess: true,
              appliedVersion: 0,
              resyncRequired: false,
              isComplete: false,
              processedChunksCount: 0,
              pendingChunksCount: 0,
              diagnostics: [],
              superseded: true
            }
          });
          return;
        }
        sendResponse({ success: true, data: wasmLoader.analyzeIncremental(message.payload) });
        break;
      }

      case MessageTypes.EngineInspect:
        sendResponse({ success: true, data: wasmLoader.inspect(message.payload) });
        break;

      case MessageTypes.EngineLookupWord:
        sendResponse({ success: true, data: wasmLoader.lookupWord(message.payload) });
        break;

      case MessageTypes.EngineGetCatalog:
        sendResponse({ success: true, data: wasmLoader.getCatalog() });
        break;

      case MessageTypes.EngineUpdateUserLexicon:
        sendResponse({
          success: true,
          data: wasmLoader.updateUserLexicon(message.payload, message.payload.revision)
        });
        break;
    }
  } catch (error: unknown) {
    sendResponse({
      success: false,
      error: error instanceof Error ? error.message : String(error)
    });
  }
}
