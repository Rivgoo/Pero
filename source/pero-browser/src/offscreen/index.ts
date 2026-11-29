import { DefaultLanguageCode, StorageKeys } from '../shared/constants';
import { WasmLoader } from '../core/services/WasmLoader';
import {
  BaseMessage,
  isOffscreenMessage,
  MessageResponse,
  MessageTypes
} from '../shared/messages';

const wasmLoader = WasmLoader.getInstance();

wasmLoader.initialize().catch(console.error);

if (typeof chrome !== 'undefined' && chrome.storage?.onChanged) {
  chrome.storage.onChanged.addListener((changes, area) => {
    if (area !== 'local') return;

    if (changes[StorageKeys.DebugMode]) {
      wasmLoader.setDebugLogging(Boolean(changes[StorageKeys.DebugMode].newValue));
    }

    if (changes[StorageKeys.UserLexicon]) {
      const nextRaw = changes[StorageKeys.UserLexicon].newValue;
      const words = Array.isArray(nextRaw)
        ? nextRaw.filter((w): w is string => typeof w === 'string' && w.trim().length > 0)
        : [];

      wasmLoader.initialize().then((initRes) => {
        if (!initRes.isSuccess) return;

        wasmLoader.updateUserLexicon({
          requestId: 'storage-sync',
          languageCode: DefaultLanguageCode,
          words,
          operation: 'ReplaceAll'
        });
      }).catch(console.error);
    }
  });
}

chrome.runtime.onMessage.addListener((message: unknown, _sender, sendResponse) => {
  if (typeof message !== 'object' || message === null || !('type' in message)) {
    return false;
  }

  const typedMessage = message as BaseMessage;

  if (typedMessage.type === MessageTypes.Ping) {
    sendResponse({ success: true } as MessageResponse<void>);
    return false;
  }

  if (isOffscreenMessage(message)) {
    handleOffscreenMessage(message, sendResponse);
    return true;
  }

  return false;
});

async function handleOffscreenMessage(
  message: ReturnType<typeof isOffscreenMessage> extends (m: unknown) => m is infer U ? U : never,
  sendResponse: (response: MessageResponse<unknown>) => void
): Promise<void> {
  try {
    const initRes = await wasmLoader.initialize();
    if (!initRes.isSuccess) {
      sendResponse({
        success: false,
        error: initRes.error?.description ?? 'WASM Engine failed to initialize.'
      });
      return;
    }

    switch (message.type) {
      case MessageTypes.OffscreenAnalyze:
        sendResponse({ success: true, data: wasmLoader.analyze(message.payload) });
        break;
      case MessageTypes.OffscreenInspect:
        sendResponse({ success: true, data: wasmLoader.inspect(message.payload) });
        break;
      case MessageTypes.OffscreenLookupWord:
        sendResponse({ success: true, data: wasmLoader.lookupWord(message.payload) });
        break;
      case MessageTypes.OffscreenGetCatalog:
        sendResponse({ success: true, data: wasmLoader.getCatalog() });
        break;
      case MessageTypes.OffscreenUpdateUserLexicon:
        sendResponse({ success: true, data: wasmLoader.updateUserLexicon(message.payload) });
        break;
    }
  } catch (error) {
    sendResponse({
      success: false,
      error: (error as Error).message
    });
  }
}
