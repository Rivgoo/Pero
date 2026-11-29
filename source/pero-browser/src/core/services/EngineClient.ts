import { DefaultLanguageCode } from '../../shared/config/constants';
import type {
  AnalysisProfileOverrides,
  AnalyzeResponse,
  CatalogResponse,
  EngineStatusResponse,
  InspectRequest,
  InspectResponse,
  LookupWordRequest,
  LookupWordResponse,
  UserLexiconOperation,
  UserLexiconResponse
} from '../../shared/contracts/engine.contracts';
import {
  MessageTypes,
  type EngineAnalyzeEnvelope,
  type EngineAnalyzeMessage,
  type EngineGetCatalogMessage,
  type EngineGetStatusMessage,
  type EngineInspectMessage,
  type EngineLookupWordMessage,
  type EngineRestartWorkerMessage,
  type EngineUpdateUserLexiconMessage,
  type MessageResponse
} from '../../shared/contracts/messages.contracts';
import type { PeroRuleProfile } from '../../shared/contracts/storage.contracts';
import { storageRepository } from './StorageRepository';

export interface AnalyzeTextOptions {
  readonly languageCode?: string;
  readonly includeTelemetry?: boolean;
  readonly sessionIgnoredWords?: ReadonlyArray<string>;
  readonly sessionKey?: string;
  readonly sequence?: number;
  readonly profileOverrides?: AnalysisProfileOverrides;
}

export interface InspectTextOptions {
  readonly languageCode?: string;
  readonly profileOverrides?: AnalysisProfileOverrides;
}

function buildProfilePayload(
  stored: PeroRuleProfile,
  overrides?: AnalysisProfileOverrides,
  sessionIgnoredWords?: ReadonlyArray<string>
): AnalysisProfileOverrides {
  const disabledRules = overrides?.disabledRules ?? stored.disabledRules;
  const disabledCategories = overrides?.disabledCategories ?? stored.disabledCategories;
  const severityOverrides = overrides?.severityOverrides ?? stored.severityOverrides;
  const ignored = overrides?.sessionIgnoredWords ?? sessionIgnoredWords;
  const maxSuggestions = overrides?.maxSuggestionsPerDiagnostic ?? stored.maxSuggestionsPerDiagnostic;

  const languageOptions: Record<string, string> = {
    enableDeepFuzzy: String(stored.enableDeepFuzzy),
    ...(overrides?.languageOptions ?? {})
  };

  return {
    disabledRules: disabledRules.length > 0 ? disabledRules : undefined,
    disabledCategories: disabledCategories.length > 0 ? disabledCategories : undefined,
    severityOverrides:
      Object.keys(severityOverrides).length > 0 ? severityOverrides : undefined,
    sessionIgnoredWords: ignored && ignored.length > 0 ? ignored : undefined,
    languageOptions,
    maxSuggestionsPerDiagnostic: maxSuggestions
  };
}

export class EngineClient {
  static async analyzeText(
    text: string,
    languageCodeOrOptions?: string | AnalyzeTextOptions,
    includeTelemetryLegacy?: boolean
  ): Promise<AnalyzeResponse> {
    const opts: AnalyzeTextOptions =
      typeof languageCodeOrOptions === 'string'
        ? { languageCode: languageCodeOrOptions, includeTelemetry: includeTelemetryLegacy }
        : (languageCodeOrOptions ?? {});

    const languageCode = opts.languageCode ?? DefaultLanguageCode;
    const requestId = crypto.randomUUID();

    try {
      EngineClient.ensureValidContext();
      const [prefs, ruleProfile] = await Promise.all([
        storageRepository.getPreferences(),
        storageRepository.getRuleProfile()
      ]);

      const profileFields = buildProfilePayload(
        ruleProfile,
        opts.profileOverrides,
        opts.sessionIgnoredWords
      );

      const payload: EngineAnalyzeEnvelope = {
        requestId,
        text,
        languageCode,
        ...profileFields,
        includeTelemetry: opts.includeTelemetry ?? prefs.debugMode,
        sessionKey: opts.sessionKey,
        sequence: opts.sequence
      };

      const message: EngineAnalyzeMessage<'background'> = {
        target: 'background',
        type: MessageTypes.EngineAnalyze,
        payload
      };

      const response = (await chrome.runtime.sendMessage(message)) as
        | MessageResponse<AnalyzeResponse>
        | undefined;

      if (response?.success && response.data) {
        return response.data;
      }

      return {
        requestId,
        isSuccess: false,
        diagnostics: [],
        error: {
          code: 'Bridge.AnalyzeFailed',
          description: response?.error ?? 'Немає відповіді від фонового обробника.',
          errorType: 'ResourceUnavailable'
        }
      };
    } catch (error: unknown) {
      return {
        requestId,
        isSuccess: false,
        diagnostics: [],
        error: {
          code: 'Bridge.ContextError',
          description: error instanceof Error ? error.message : String(error),
          errorType: 'Failure'
        }
      };
    }
  }

  static async inspectText(
    text: string,
    languageCodeOrOptions?: string | InspectTextOptions
  ): Promise<InspectResponse> {
    const opts: InspectTextOptions =
      typeof languageCodeOrOptions === 'string'
        ? { languageCode: languageCodeOrOptions }
        : (languageCodeOrOptions ?? {});

    const languageCode = opts.languageCode ?? DefaultLanguageCode;
    const requestId = crypto.randomUUID();

    try {
      EngineClient.ensureValidContext();
      const ruleProfile = await storageRepository.getRuleProfile();
      const profileFields = buildProfilePayload(ruleProfile, opts.profileOverrides);

      const payload: InspectRequest = {
        requestId,
        text,
        languageCode,
        ...profileFields
      };

      const message: EngineInspectMessage<'background'> = {
        target: 'background',
        type: MessageTypes.EngineInspect,
        payload
      };

      const response = (await chrome.runtime.sendMessage(message)) as
        | MessageResponse<InspectResponse>
        | undefined;

      if (response?.success && response.data) {
        return response.data;
      }

      return {
        requestId,
        isSuccess: false,
        diagnostics: [],
        sourceMapIsIdentity: true,
        error: {
          code: 'Bridge.InspectFailed',
          description: response?.error ?? 'Немає відповіді від фонового обробника.',
          errorType: 'ResourceUnavailable'
        }
      };
    } catch (error: unknown) {
      return {
        requestId,
        isSuccess: false,
        diagnostics: [],
        sourceMapIsIdentity: true,
        error: {
          code: 'Bridge.ContextError',
          description: error instanceof Error ? error.message : String(error),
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
    const requestId = crypto.randomUUID();
    try {
      EngineClient.ensureValidContext();

      const payload: LookupWordRequest = {
        requestId,
        languageCode,
        word,
        includeParadigm
      };

      const message: EngineLookupWordMessage<'background'> = {
        target: 'background',
        type: MessageTypes.EngineLookupWord,
        payload
      };

      const response = (await chrome.runtime.sendMessage(message)) as
        | MessageResponse<LookupWordResponse>
        | undefined;

      if (response?.success && response.data) {
        return response.data;
      }

      return {
        requestId,
        isSuccess: false,
        languageCode,
        queryWord: word,
        normalizedWord: word,
        isKnownInUserLexicon: false,
        entries: [],
        paradigms: [],
        error: {
          code: 'Bridge.LookupFailed',
          description: response?.error ?? 'Немає відповіді від фонового обробника.',
          errorType: 'ResourceUnavailable'
        }
      };
    } catch (error: unknown) {
      return {
        requestId,
        isSuccess: false,
        languageCode,
        queryWord: word,
        normalizedWord: word,
        isKnownInUserLexicon: false,
        entries: [],
        paradigms: [],
        error: {
          code: 'Bridge.ContextError',
          description: error instanceof Error ? error.message : String(error),
          errorType: 'Failure'
        }
      };
    }
  }

  static async getCatalog(): Promise<CatalogResponse> {
    try {
      EngineClient.ensureValidContext();

      const message: EngineGetCatalogMessage<'background'> = {
        target: 'background',
        type: MessageTypes.EngineGetCatalog
      };

      const response = (await chrome.runtime.sendMessage(message)) as
        | MessageResponse<CatalogResponse>
        | undefined;

      if (response?.success && response.data) {
        if (response.data.isSuccess) {
          storageRepository.setCatalogCache(response.data).catch((err: unknown) => {
            console.warn('Pero: Failed to cache catalog:', err);
          });
        }
        return response.data;
      }

      return {
        isSuccess: false,
        engineVersion: '0.0.0',
        registeredLanguages: [],
        languages: [],
        error: {
          code: 'Bridge.CatalogFailed',
          description: response?.error ?? 'Немає відповіді від фонового обробника.',
          errorType: 'ResourceUnavailable'
        }
      };
    } catch (error: unknown) {
      return {
        isSuccess: false,
        engineVersion: '0.0.0',
        registeredLanguages: [],
        languages: [],
        error: {
          code: 'Bridge.ContextError',
          description: error instanceof Error ? error.message : String(error),
          errorType: 'Failure'
        }
      };
    }
  }

  static async getEngineStatus(): Promise<EngineStatusResponse> {
    try {
      EngineClient.ensureValidContext();

      const message: EngineGetStatusMessage<'background'> = {
        target: 'background',
        type: MessageTypes.EngineGetStatus
      };

      const response = (await chrome.runtime.sendMessage(message)) as
        | MessageResponse<EngineStatusResponse>
        | undefined;

      if (response?.success && response.data) {
        return response.data;
      }

      return {
        state: 'error',
        hasOffscreenDocument: false,
        lastError: response?.error ?? 'Не вдалося отримати стан рушія.'
      };
    } catch (error: unknown) {
      return {
        state: 'error',
        hasOffscreenDocument: false,
        lastError: error instanceof Error ? error.message : String(error)
      };
    }
  }

  static async restartWorker(): Promise<boolean> {
    try {
      EngineClient.ensureValidContext();
      const message: EngineRestartWorkerMessage = {
        target: 'background',
        type: MessageTypes.EngineRestartWorker
      };
      const response = (await chrome.runtime.sendMessage(message)) as
        | MessageResponse<void>
        | undefined;
      return Boolean(response?.success);
    } catch {
      return false;
    }
  }

  static async updateUserLexicon(
    words: ReadonlyArray<string>,
    operation: UserLexiconOperation = 'ReplaceAll',
    languageCode: string = DefaultLanguageCode,
    revision?: number
  ): Promise<UserLexiconResponse> {
    const requestId = crypto.randomUUID();
    try {
      EngineClient.ensureValidContext();

      const message: EngineUpdateUserLexiconMessage<'background'> = {
        target: 'background',
        type: MessageTypes.EngineUpdateUserLexicon,
        payload: {
          requestId,
          languageCode,
          words,
          operation,
          revision
        }
      };

      const response = (await chrome.runtime.sendMessage(message)) as
        | MessageResponse<UserLexiconResponse>
        | undefined;

      if (response?.success && response.data) {
        return response.data;
      }

      return {
        requestId,
        isSuccess: false,
        languageCode,
        wordCount: 0,
        words: [],
        error: {
          code: 'Bridge.UpdateUserLexiconFailed',
          description: response?.error ?? 'Немає відповіді від фонового обробника.',
          errorType: 'ResourceUnavailable'
        }
      };
    } catch (error: unknown) {
      return {
        requestId,
        isSuccess: false,
        languageCode,
        wordCount: 0,
        words: [],
        error: {
          code: 'Bridge.ContextError',
          description: error instanceof Error ? error.message : String(error),
          errorType: 'Failure'
        }
      };
    }
  }

  /**
   * Single-source UserLexicon mutation: persists with a monotonic revision stamp and performs
   * a revision-guarded sync so offscreen never executes duplicate ReplaceAll RPCs (Fixes B-09).
   */
  static async addWordToUserLexicon(word: string): Promise<UserLexiconResponse> {
    const { lexicon } = await storageRepository.addUserLexiconWord(word);
    return EngineClient.updateUserLexicon(
      lexicon.words,
      'ReplaceAll',
      DefaultLanguageCode,
      lexicon.revision
    );
  }

  static async replaceUserLexiconWords(words: ReadonlyArray<string>): Promise<UserLexiconResponse> {
    const lexicon = await storageRepository.setUserLexiconWords(words);
    return EngineClient.updateUserLexicon(
      lexicon.words,
      'ReplaceAll',
      DefaultLanguageCode,
      lexicon.revision
    );
  }

  private static ensureValidContext(): void {
    if (typeof chrome === 'undefined' || !chrome.runtime?.id) {
      throw new Error('Контекст розширення недійсний.');
    }
  }
}
