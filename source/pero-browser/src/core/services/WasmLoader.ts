import { DefaultLanguageCode, StorageKeys } from '../../shared/constants';
import {
  AnalyzeRequest,
  AnalyzeResponse,
  CatalogResponse,
  InitializeRequest,
  InitializeResponse,
  InspectRequest,
  InspectResponse,
  LookupWordRequest,
  LookupWordResponse,
  UserLexiconRequest,
  UserLexiconResponse
} from '../../shared/contracts';
import { DebugLogger } from './DebugLogger';

interface DotnetEngine {
  readonly InitializeAsync: (optionsJson?: string) => Promise<string>;
  readonly SetDebugLogging: (enabled: boolean) => void;
  readonly Analyze: (requestJson: string) => string;
  readonly Inspect: (requestJson: string) => string;
  readonly LookupWord: (requestJson: string) => string;
  readonly GetCatalog: () => string;
  readonly UpdateUserLexicon: (requestJson: string) => string;
}

interface DotnetExports {
  readonly Pero: {
    readonly WasmHost: {
      readonly Engine: DotnetEngine;
    };
  };
}

export class WasmLoader {
  private static instance: WasmLoader;
  private dotnetExports: DotnetExports | null = null;
  private initPromise: Promise<InitializeResponse> | null = null;
  private readonly logger: DebugLogger;

  private constructor() {
    this.logger = DebugLogger.getInstance();
  }

  static getInstance(): WasmLoader {
    if (!WasmLoader.instance) {
      WasmLoader.instance = new WasmLoader();
    }
    return WasmLoader.instance;
  }

  async initialize(): Promise<InitializeResponse> {
    if (this.dotnetExports && this.initPromise) {
      return this.initPromise;
    }

    if (!this.initPromise) {
      this.initPromise = this.loadAndInitializeEngine();
    }

    return this.initPromise;
  }

  setDebugLogging(enabled: boolean): void {
    if (!this.dotnetExports) return;
    this.dotnetExports.Pero.WasmHost.Engine.SetDebugLogging(enabled);
  }

  analyze(request: AnalyzeRequest): AnalyzeResponse {
    const engine = this.requireEngine();
    const startMs = performance.now();
    const shouldLog = Boolean(request.debug) || this.logger.getIsEnabled();

    try {
      const jsonIn = JSON.stringify(request);
      if (shouldLog) {
        this.logger.logRequest('Analyze', jsonIn);
      }

      const jsonOut = engine.Analyze(jsonIn);
      const endMs = performance.now();

      if (shouldLog) {
        this.logger.logResponse('Analyze', jsonOut, endMs - startMs);
      }

      return JSON.parse(jsonOut) as AnalyzeResponse;
    } catch (error) {
      console.error('Pero: Analyze execution failed', error);
      return {
        requestId: request.requestId,
        isSuccess: false,
        diagnostics: [],
        error: {
          code: 'Wasm.AnalyzeFailed',
          description: (error as Error).message,
          errorType: 'Failure'
        }
      };
    }
  }

  inspect(request: InspectRequest): InspectResponse {
    const engine = this.requireEngine();
    const startMs = performance.now();
    const shouldLog = this.logger.getIsEnabled();

    try {
      const jsonIn = JSON.stringify(request);
      if (shouldLog) {
        this.logger.logRequest('Inspect', jsonIn);
      }

      const jsonOut = engine.Inspect(jsonIn);
      const endMs = performance.now();

      if (shouldLog) {
        this.logger.logResponse('Inspect', jsonOut, endMs - startMs);
      }

      return JSON.parse(jsonOut) as InspectResponse;
    } catch (error) {
      console.error('Pero: Inspect execution failed', error);
      return {
        requestId: request.requestId,
        isSuccess: false,
        diagnostics: [],
        sourceMapIsIdentity: true,
        error: {
          code: 'Wasm.InspectFailed',
          description: (error as Error).message,
          errorType: 'Failure'
        }
      };
    }
  }

  lookupWord(request: LookupWordRequest): LookupWordResponse {
    const engine = this.requireEngine();
    const startMs = performance.now();
    const shouldLog = this.logger.getIsEnabled();

    try {
      const jsonIn = JSON.stringify(request);
      if (shouldLog) {
        this.logger.logRequest('LookupWord', jsonIn);
      }

      const jsonOut = engine.LookupWord(jsonIn);
      const endMs = performance.now();

      if (shouldLog) {
        this.logger.logResponse('LookupWord', jsonOut, endMs - startMs);
      }

      return JSON.parse(jsonOut) as LookupWordResponse;
    } catch (error) {
      console.error('Pero: LookupWord execution failed', error);
      return {
        requestId: request.requestId,
        isSuccess: false,
        languageCode: request.languageCode,
        queryWord: request.word,
        normalizedWord: request.word,
        isKnownInUserLexicon: false,
        entries: [],
        paradigms: [],
        error: {
          code: 'Wasm.LookupFailed',
          description: (error as Error).message,
          errorType: 'Failure'
        }
      };
    }
  }

  getCatalog(): CatalogResponse {
    const engine = this.requireEngine();
    const startMs = performance.now();
    const shouldLog = this.logger.getIsEnabled();

    try {
      const jsonOut = engine.GetCatalog();
      const endMs = performance.now();

      if (shouldLog) {
        this.logger.logResponse('GetCatalog', jsonOut, endMs - startMs);
      }

      return JSON.parse(jsonOut) as CatalogResponse;
    } catch (error) {
      console.error('Pero: GetCatalog execution failed', error);
      return {
        isSuccess: false,
        engineVersion: '0.0.0',
        registeredLanguages: [],
        languages: [],
        error: {
          code: 'Wasm.CatalogFailed',
          description: (error as Error).message,
          errorType: 'Failure'
        }
      };
    }
  }

  updateUserLexicon(request: UserLexiconRequest): UserLexiconResponse {
    const engine = this.requireEngine();
    const startMs = performance.now();
    const shouldLog = this.logger.getIsEnabled();

    try {
      const jsonIn = JSON.stringify(request);
      if (shouldLog) {
        this.logger.logRequest('UpdateUserLexicon', jsonIn);
      }

      const jsonOut = engine.UpdateUserLexicon(jsonIn);
      const endMs = performance.now();

      if (shouldLog) {
        this.logger.logResponse('UpdateUserLexicon', jsonOut, endMs - startMs);
      }

      return JSON.parse(jsonOut) as UserLexiconResponse;
    } catch (error) {
      console.error('Pero: UpdateUserLexicon execution failed', error);
      return {
        requestId: request.requestId,
        isSuccess: false,
        languageCode: request.languageCode || DefaultLanguageCode,
        wordCount: 0,
        words: [],
        error: {
          code: 'Wasm.UpdateUserLexiconFailed',
          description: (error as Error).message,
          errorType: 'Failure'
        }
      };
    }
  }

  private requireEngine(): DotnetEngine {
    if (!this.dotnetExports) {
      throw new Error('WASM Runtime not initialized.');
    }
    return this.dotnetExports.Pero.WasmHost.Engine;
  }

  private async loadAndInitializeEngine(): Promise<InitializeResponse> {
    try {
      const dotnetUrl = chrome.runtime.getURL('wasm/dotnet.js');
      // @ts-ignore
      const { dotnet } = await import(/* @vite-ignore */ dotnetUrl);

      const { getAssemblyExports, getConfig } = await dotnet
        .withDiagnosticTracing(false)
        .create();

      const config = getConfig();
      const exports = (await getAssemblyExports(config.mainAssemblyName)) as DotnetExports;
      this.dotnetExports = exports;

      const initOptions = await this.readPersistedInitOptions();
      const initJsonOut = await exports.Pero.WasmHost.Engine.InitializeAsync(JSON.stringify(initOptions));
      const parsed = JSON.parse(initJsonOut) as InitializeResponse;

      if (!parsed.isSuccess) {
        this.initPromise = null;
      }

      return parsed;
    } catch (error) {
      this.initPromise = null;
      this.dotnetExports = null;
      throw new Error(`Pero: WASM Load Failed - ${(error as Error).message}`);
    }
  }

  private async readPersistedInitOptions(): Promise<InitializeRequest> {
    if (typeof chrome === 'undefined' || !chrome.storage?.local) {
      return { enableDebugLogging: false, userLexiconWords: [] };
    }

    const stored = await chrome.storage.local.get([StorageKeys.DebugMode, StorageKeys.UserLexicon]);
    const debugEnabled = Boolean(stored[StorageKeys.DebugMode]);
    const rawWords = stored[StorageKeys.UserLexicon];
    const words = Array.isArray(rawWords)
      ? rawWords.filter((w): w is string => typeof w === 'string' && w.trim().length > 0)
      : [];

    return {
      enableDebugLogging: debugEnabled,
      userLexiconWords: words
    };
  }
}
