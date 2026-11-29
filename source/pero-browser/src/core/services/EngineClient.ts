import { DefaultLanguageCode, StorageKeys } from '../../shared/constants';
import {
  AnalyzeRequest,
  AnalyzeResponse,
  CatalogResponse,
  InspectRequest,
  InspectResponse,
  LookupWordRequest,
  LookupWordResponse,
  UserLexiconOperation,
  UserLexiconRequest,
  UserLexiconResponse
} from '../../shared/contracts';
import {
  AnalyzeRequestMessage,
  GetCatalogRequestMessage,
  InspectRequestMessage,
  LookupWordRequestMessage,
  MessageResponse,
  MessageTypes,
  UpdateUserLexiconRequestMessage
} from '../../shared/messages';

interface PersistedPreferences {
  readonly isDebugMode: boolean;
  readonly disabledRules: ReadonlyArray<string>;
}

export class EngineClient {
  static async analyzeText(
    text: string,
    languageCode: string = DefaultLanguageCode,
    includeTelemetry?: boolean
  ): Promise<AnalyzeResponse> {
    try {
      EngineClient.ensureValidContext();
      const prefs = await EngineClient.readPreferences();

      const payload: AnalyzeRequest = {
        requestId: crypto.randomUUID(),
        text,
        languageCode,
        disabledRules: prefs.disabledRules.length > 0 ? prefs.disabledRules : undefined,
        includeTelemetry: includeTelemetry ?? prefs.isDebugMode,
        debug: prefs.isDebugMode
      };

      const message: AnalyzeRequestMessage = {
        type: MessageTypes.AnalyzeRequest,
        payload
      };

      const response = (await chrome.runtime.sendMessage(message)) as MessageResponse<AnalyzeResponse>;
      if (response?.success && response.data) {
        return response.data;
      }

      return {
        requestId: payload.requestId,
        isSuccess: false,
        diagnostics: [],
        error: {
          code: 'Bridge.AnalyzeFailed',
          description: response?.error ?? 'No response from offscreen worker.',
          errorType: 'ResourceUnavailable'
        }
      };
    } catch (error) {
      return {
        requestId: '',
        isSuccess: false,
        diagnostics: [],
        error: {
          code: 'Bridge.ContextError',
          description: (error as Error).message,
          errorType: 'Failure'
        }
      };
    }
  }

  static async inspectText(
    text: string,
    languageCode: string = DefaultLanguageCode
  ): Promise<InspectResponse> {
    try {
      EngineClient.ensureValidContext();
      const prefs = await EngineClient.readPreferences();

      const payload: InspectRequest = {
        requestId: crypto.randomUUID(),
        text,
        languageCode,
        disabledRules: prefs.disabledRules.length > 0 ? prefs.disabledRules : undefined
      };

      const message: InspectRequestMessage = {
        type: MessageTypes.InspectRequest,
        payload
      };

      const response = (await chrome.runtime.sendMessage(message)) as MessageResponse<InspectResponse>;
      if (response?.success && response.data) {
        return response.data;
      }

      return {
        requestId: payload.requestId,
        isSuccess: false,
        diagnostics: [],
        sourceMapIsIdentity: true,
        error: {
          code: 'Bridge.InspectFailed',
          description: response?.error ?? 'No response from offscreen worker.',
          errorType: 'ResourceUnavailable'
        }
      };
    } catch (error) {
      return {
        requestId: '',
        isSuccess: false,
        diagnostics: [],
        sourceMapIsIdentity: true,
        error: {
          code: 'Bridge.ContextError',
          description: (error as Error).message,
          errorType: 'Failure'
        }
      };
    }
  }

  static async lookupWord(
    word: string,
    includeParadigm: boolean = true,
    languageCode: string = DefaultLanguageCode
  ): Promise<LookupWordResponse> {
    try {
      EngineClient.ensureValidContext();

      const payload: LookupWordRequest = {
        requestId: crypto.randomUUID(),
        languageCode,
        word,
        includeParadigm
      };

      const message: LookupWordRequestMessage = {
        type: MessageTypes.LookupWordRequest,
        payload
      };

      const response = (await chrome.runtime.sendMessage(message)) as MessageResponse<LookupWordResponse>;
      if (response?.success && response.data) {
        return response.data;
      }

      return {
        requestId: payload.requestId,
        isSuccess: false,
        languageCode,
        queryWord: word,
        normalizedWord: word,
        isKnownInUserLexicon: false,
        entries: [],
        paradigms: [],
        error: {
          code: 'Bridge.LookupFailed',
          description: response?.error ?? 'No response from offscreen worker.',
          errorType: 'ResourceUnavailable'
        }
      };
    } catch (error) {
      return {
        requestId: '',
        isSuccess: false,
        languageCode,
        queryWord: word,
        normalizedWord: word,
        isKnownInUserLexicon: false,
        entries: [],
        paradigms: [],
        error: {
          code: 'Bridge.ContextError',
          description: (error as Error).message,
          errorType: 'Failure'
        }
      };
    }
  }

  static async getCatalog(): Promise<CatalogResponse> {
    try {
      EngineClient.ensureValidContext();

      const message: GetCatalogRequestMessage = {
        type: MessageTypes.GetCatalogRequest
      };

      const response = (await chrome.runtime.sendMessage(message)) as MessageResponse<CatalogResponse>;
      if (response?.success && response.data) {
        return response.data;
      }

      return {
        isSuccess: false,
        engineVersion: '0.0.0',
        registeredLanguages: [],
        languages: [],
        error: {
          code: 'Bridge.CatalogFailed',
          description: response?.error ?? 'No response from offscreen worker.',
          errorType: 'ResourceUnavailable'
        }
      };
    } catch (error) {
      return {
        isSuccess: false,
        engineVersion: '0.0.0',
        registeredLanguages: [],
        languages: [],
        error: {
          code: 'Bridge.ContextError',
          description: (error as Error).message,
          errorType: 'Failure'
        }
      };
    }
  }

  static async updateUserLexicon(
    words: ReadonlyArray<string>,
    operation: UserLexiconOperation = 'ReplaceAll',
    languageCode: string = DefaultLanguageCode
  ): Promise<UserLexiconResponse> {
    try {
      EngineClient.ensureValidContext();

      const payload: UserLexiconRequest = {
        requestId: crypto.randomUUID(),
        languageCode,
        words,
        operation
      };

      const message: UpdateUserLexiconRequestMessage = {
        type: MessageTypes.UpdateUserLexiconRequest,
        payload
      };

      const response = (await chrome.runtime.sendMessage(message)) as MessageResponse<UserLexiconResponse>;
      if (response?.success && response.data) {
        return response.data;
      }

      return {
        requestId: payload.requestId,
        isSuccess: false,
        languageCode,
        wordCount: 0,
        words: [],
        error: {
          code: 'Bridge.UpdateUserLexiconFailed',
          description: response?.error ?? 'No response from offscreen worker.',
          errorType: 'ResourceUnavailable'
        }
      };
    } catch (error) {
      return {
        requestId: '',
        isSuccess: false,
        languageCode,
        wordCount: 0,
        words: [],
        error: {
          code: 'Bridge.ContextError',
          description: (error as Error).message,
          errorType: 'Failure'
        }
      };
    }
  }

  static async addWordToUserLexicon(word: string): Promise<UserLexiconResponse> {
    const trimmed = word.trim();
    if (!trimmed) {
      return {
        requestId: '',
        isSuccess: false,
        languageCode: DefaultLanguageCode,
        wordCount: 0,
        words: []
      };
    }

    const stored = await chrome.storage.local.get(StorageKeys.UserLexicon);
    const existingRaw = stored[StorageKeys.UserLexicon];
    const existing = Array.isArray(existingRaw)
      ? existingRaw.filter((w): w is string => typeof w === 'string' && w.trim().length > 0)
      : [];

    const hasWord = existing.some(w => w.localeCompare(trimmed, 'uk', { sensitivity: 'accent' }) === 0);
    const updated = hasWord ? existing : [...existing, trimmed];

    if (!hasWord) {
      await chrome.storage.local.set({ [StorageKeys.UserLexicon]: updated });
    }

    return EngineClient.updateUserLexicon(updated, 'ReplaceAll', DefaultLanguageCode);
  }

  private static ensureValidContext(): void {
    if (!chrome.runtime?.id) {
      throw new Error('Extension context invalidated.');
    }
  }

  private static async readPreferences(): Promise<PersistedPreferences> {
    const storage = await chrome.storage.local.get([StorageKeys.DebugMode, StorageKeys.DisabledRules]);
    const isDebugMode = Boolean(storage[StorageKeys.DebugMode]);
    const rawDisabled = storage[StorageKeys.DisabledRules];
    const disabledRules = Array.isArray(rawDisabled)
      ? rawDisabled.filter((id): id is string => typeof id === 'string' && id.trim().length > 0)
      : [];

    return {
      isDebugMode,
      disabledRules
    };
  }
}
