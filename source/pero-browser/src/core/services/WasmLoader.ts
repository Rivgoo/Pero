import { DefaultLanguageCode } from '../../shared/config/constants';
import type {
  AnalyzeRequest,
  AnalyzeResponse,
  CatalogResponse,
  EngineLifecycleState,
  EngineStatusResponse,
  IncrementalAnalyzeRequest,
  IncrementalAnalyzeResponse,
  InitializeRequest,
  InitializeResponse,
  InspectRequest,
  InspectResponse,
  LookupWordRequest,
  LookupWordResponse,
  UserLexiconRequest,
  UserLexiconResponse
} from '../../shared/contracts/engine.contracts';
import { DebugLogger } from './DebugLogger';
import { storageRepository } from './StorageRepository';

interface DotnetEngine {
  readonly InitializeAsync: (optionsJson?: string) => Promise<string>;
  readonly SetDebugLogging: (enabled: boolean) => void;
  readonly Analyze: (requestJson: string) => string;
  readonly AnalyzeIncremental: (requestJson: string) => string;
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
  private static instance: WasmLoader | null = null;
  private dotnetExports: DotnetExports | null = null;
  private initPromise: Promise<InitializeResponse> | null = null;
  private readonly logger: DebugLogger;

  private lifecycleState: EngineLifecycleState = 'cold';
  private engineVersion: string | undefined;
  private initializationTimeMs: number | undefined;
  private appliedLexiconRevision = -1;
  private lastError: string | undefined;

  private constructor() {
    this.logger = DebugLogger.getInstance();
  }

  static getInstance(): WasmLoader {
    if (!WasmLoader.instance) {
      WasmLoader.instance = new WasmLoader();
    }
    return WasmLoader.instance;
  }

  getStatus(): EngineStatusResponse {
    return {
      state: this.lifecycleState,
      hasOffscreenDocument: true,
      engineVersion: this.engineVersion,
      initializationTimeMs: this.initializationTimeMs,
      appliedLexiconRevision: this.appliedLexiconRevision >= 0 ? this.appliedLexiconRevision : undefined,
      lastError: this.lastError
    };
  }

  async initialize(): Promise<InitializeResponse> {
    if (this.dotnetExports && this.initPromise && this.lifecycleState === 'ready') {
      return this.initPromise;
    }

    if (!this.initPromise) {
      this.lifecycleState = 'initializing';
      this.lastError = undefined;
      this.initPromise = this.loadAndInitializeEngine();
    }

    return this.initPromise;
  }

  setDebugLogging(enabled: boolean): void {
    this.logger.setEnabled(enabled);
    if (!this.dotnetExports) return;
    this.dotnetExports.Pero.WasmHost.Engine.SetDebugLogging(enabled);
  }

  syncUserLexiconRevision(revision: number, words: ReadonlyArray<string>): UserLexiconResponse | null {
    if (!this.dotnetExports || this.lifecycleState !== 'ready') {
      return null;
    }
    if (revision <= this.appliedLexiconRevision) {
      return null;
    }

    const response = this.updateUserLexicon({
      requestId: `rev-${revision}`,
      languageCode: DefaultLanguageCode,
      words,
      operation: 'ReplaceAll'
    });

    if (response.isSuccess) {
      this.appliedLexiconRevision = revision;
    }
    return response;
  }

  analyze(request: AnalyzeRequest): AnalyzeResponse {
    const engine = this.requireEngine();
    const startMs = performance.now();
    const shouldLog = this.logger.getIsEnabled();

    const cleanDto: AnalyzeRequest = {
      requestId: request.requestId,
      text: request.text,
      languageCode: request.languageCode,
      disabledRules: request.disabledRules,
      disabledCategories: request.disabledCategories,
      severityOverrides: request.severityOverrides,
      sessionIgnoredWords: request.sessionIgnoredWords,
      languageOptions: request.languageOptions,
      maxSuggestionsPerDiagnostic: request.maxSuggestionsPerDiagnostic,
      includeTelemetry: request.includeTelemetry
    };

    try {
      const jsonIn = JSON.stringify(cleanDto);
      if (shouldLog) {
        this.logger.logRequest('Analyze', jsonIn);
      }

      const jsonOut = engine.Analyze(jsonIn);
      const endMs = performance.now();

      if (shouldLog) {
        this.logger.logResponse('Analyze', jsonOut, endMs - startMs);
      }

      return JSON.parse(jsonOut) as AnalyzeResponse;
    } catch (error: unknown) {
      console.error('Pero: Analyze execution failed', error);
      return {
        requestId: request.requestId,
        isSuccess: false,
        diagnostics: [],
        error: {
          code: 'Wasm.AnalyzeFailed',
          description: error instanceof Error ? error.message : String(error),
          errorType: 'Failure'
        }
      };
    }
  }

  analyzeIncremental(request: IncrementalAnalyzeRequest): IncrementalAnalyzeResponse {
    const engine = this.requireEngine();
    const startMs = performance.now();
    const shouldLog = this.logger.getIsEnabled();

    const cleanDto: IncrementalAnalyzeRequest = {
      requestId: request.requestId,
      sessionKey: request.sessionKey,
      baseVersion: request.baseVersion,
      targetVersion: request.targetVersion,
      mode: request.mode,
      languageCode: request.languageCode,
      fullText: request.fullText,
      edit: request.edit,
      expectedRawLength: request.expectedRawLength,
      expectedFnv1a32: request.expectedFnv1a32,
      viewport: request.viewport,
      disabledRules: request.disabledRules,
      disabledCategories: request.disabledCategories,
      severityOverrides: request.severityOverrides,
      sessionIgnoredWords: request.sessionIgnoredWords,
      languageOptions: request.languageOptions,
      maxSuggestionsPerDiagnostic: request.maxSuggestionsPerDiagnostic,
      timeBudgetMs: request.timeBudgetMs,
      includeTelemetry: request.includeTelemetry
    };

    try {
      const jsonIn = JSON.stringify(cleanDto);
      if (shouldLog) {
        this.logger.logRequest('AnalyzeIncremental', jsonIn);
      }

      const jsonOut = engine.AnalyzeIncremental(jsonIn);
      const endMs = performance.now();

      if (shouldLog) {
        this.logger.logResponse('AnalyzeIncremental', jsonOut, endMs - startMs);
      }

      return JSON.parse(jsonOut) as IncrementalAnalyzeResponse;
    } catch (error: unknown) {
      console.error('Pero: AnalyzeIncremental execution failed', error);
      return {
        requestId: request.requestId,
        isSuccess: false,
        appliedVersion: 0,
        resyncRequired: false,
        isComplete: false,
        processedChunksCount: 0,
        pendingChunksCount: 0,
        diagnostics: [],
        error: {
          code: 'Wasm.AnalyzeIncrementalFailed',
          description: error instanceof Error ? error.message : String(error),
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
    } catch (error: unknown) {
      console.error('Pero: Inspect execution failed', error);
      return {
        requestId: request.requestId,
        isSuccess: false,
        diagnostics: [],
        sourceMapIsIdentity: true,
        error: {
          code: 'Wasm.InspectFailed',
          description: error instanceof Error ? error.message : String(error),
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
    } catch (error: unknown) {
      console.error('Pero: LookupWord execution failed', error);
      return {
        requestId: request.requestId,
        isSuccess: false,
        languageCode: request.languageCode,
        queryWord: wordFallback(request.word),
        normalizedWord: wordFallback(request.word),
        isKnownInUserLexicon: false,
        entries: [],
        paradigms: [],
        error: {
          code: 'Wasm.LookupFailed',
          description: error instanceof Error ? error.message : String(error),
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
    } catch (error: unknown) {
      console.error('Pero: GetCatalog execution failed', error);
      return {
        isSuccess: false,
        engineVersion: '0.0.0',
        registeredLanguages: [],
        languages: [],
        error: {
          code: 'Wasm.CatalogFailed',
          description: error instanceof Error ? error.message : String(error),
          errorType: 'Failure'
        }
      };
    }
  }

  updateUserLexicon(request: UserLexiconRequest, revision?: number): UserLexiconResponse {
    const engine = this.requireEngine();
    const startMs = performance.now();
    const shouldLog = this.logger.getIsEnabled();

    if (revision !== undefined && revision <= this.appliedLexiconRevision) {
      return {
        requestId: request.requestId,
        isSuccess: true,
        languageCode: request.languageCode || DefaultLanguageCode,
        wordCount: request.words.length,
        words: request.words
      };
    }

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

      const parsed = JSON.parse(jsonOut) as UserLexiconResponse;
      if (parsed.isSuccess && revision !== undefined) {
        this.appliedLexiconRevision = revision;
      }
      return parsed;
    } catch (error: unknown) {
      console.error('Pero: UpdateUserLexicon execution failed', error);
      return {
        requestId: request.requestId,
        isSuccess: false,
        languageCode: request.languageCode || DefaultLanguageCode,
        wordCount: 0,
        words: [],
        error: {
          code: 'Wasm.UpdateUserLexiconFailed',
          description: error instanceof Error ? error.message : String(error),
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
      const dotnetModule = (await import(/* @vite-ignore */ dotnetUrl)) as {
        readonly dotnet: {
          readonly withDiagnosticTracing: (enabled: boolean) => {
            readonly create: () => Promise<{
              readonly getAssemblyExports: (name: string) => Promise<unknown>;
              readonly getConfig: () => { readonly mainAssemblyName: string };
            }>;
          };
        };
      };

      const { getAssemblyExports, getConfig } = await dotnetModule.dotnet
        .withDiagnosticTracing(false)
        .create();

      const config = getConfig();
      const exports = (await getAssemblyExports(config.mainAssemblyName)) as DotnetExports;
      this.dotnetExports = exports;

      const snapshot = await storageRepository.readSnapshot();
      const initOptions: InitializeRequest = {
        enableDebugLogging: snapshot.preferences.debugMode,
        userLexiconWords: snapshot.userLexicon.words
      };

      this.logger.setEnabled(snapshot.preferences.debugMode);

      const initJsonOut = await exports.Pero.WasmHost.Engine.InitializeAsync(
        JSON.stringify(initOptions)
      );
      const parsed = JSON.parse(initJsonOut) as InitializeResponse;

      if (!parsed.isSuccess) {
        this.lifecycleState = 'error';
        this.lastError = parsed.error?.description ?? 'Engine initialization returned failure.';
        this.initPromise = null;
        return parsed;
      }

      this.lifecycleState = 'ready';
      this.engineVersion = parsed.engineVersion;
      this.initializationTimeMs = parsed.initializationTimeMs;
      this.appliedLexiconRevision = snapshot.userLexicon.revision;

      return parsed;
    } catch (error: unknown) {
      const message = error instanceof Error ? error.message : String(error);
      this.lifecycleState = 'error';
      this.lastError = message;
      this.initPromise = null;
      this.dotnetExports = null;
      throw new Error(`Pero: WASM Load Failed - ${message}`);
    }
  }
}

function wordFallback(word: string): string {
  return word;
}
