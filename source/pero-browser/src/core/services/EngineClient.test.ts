import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  STORAGE_SCHEMA_VERSION,
  StorageKeys
} from '../../shared/config/constants';
import {
  DEFAULT_PREFERENCES,
  DEFAULT_RULE_PROFILE
} from '../../shared/contracts/storage.contracts';
import { EngineClient } from './EngineClient';

describe('EngineClient', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    EngineClient.resetConfigCacheForTesting();
  });

  it('synchronously updates cached preferences and ruleProfile via applyStorageChanges before analyzeIncremental', async () => {
    const sentMessages: unknown[] = [];

    const chromeMock = {
      runtime: {
        id: 'pero-test-ext',
        sendMessage: vi.fn(async (msg: unknown) => {
          sentMessages.push(msg);
          return {
            success: true,
            data: {
              requestId: 'r1',
              isSuccess: true,
              appliedVersion: 1,
              resyncRequired: false,
              isComplete: true,
              processedChunksCount: 1,
              pendingChunksCount: 0,
              diagnostics: []
            }
          };
        })
      },
      storage: {
        local: {
          get: vi.fn(async () => ({
            [StorageKeys.SchemaVersion]: STORAGE_SCHEMA_VERSION,
            [StorageKeys.Preferences]: DEFAULT_PREFERENCES,
            [StorageKeys.RuleProfile]: DEFAULT_RULE_PROFILE
          })),
          set: vi.fn(async () => undefined),
          remove: vi.fn(async () => undefined)
        },
        onChanged: {
          addListener: vi.fn(),
          removeListener: vi.fn()
        }
      }
    };

    vi.stubGlobal('chrome', chromeMock);
    EngineClient.resetConfigCacheForTesting();

    // First call hydrates in-memory cache from chrome.storage.local
    const firstRes = await EngineClient.analyzeIncremental({
      sessionKey: 's-1',
      baseVersion: 0,
      targetVersion: 1,
      mode: 'Full',
      fullText: 'Привіт світ.'
    });

    expect(firstRes.isSuccess).toBe(true);
    const hydrationGetCallCount = chromeMock.storage.local.get.mock.calls.length;
    expect(hydrationGetCallCount).toBeGreaterThan(0);

    // Synchronous storage push simulates SessionController forwarding changes before triggerRecheck()
    EngineClient.applyStorageChanges({
      [StorageKeys.Preferences]: {
        newValue: { ...DEFAULT_PREFERENCES, debugMode: true }
      },
      [StorageKeys.RuleProfile]: {
        newValue: {
          ...DEFAULT_RULE_PROFILE,
          disabledRules: ['UK_UA_CASE_SENTENCE_START'],
          maxSuggestionsPerDiagnostic: 3,
          enableDeepFuzzy: false
        }
      }
    });

    const secondRes = await EngineClient.analyzeIncremental({
      sessionKey: 's-1',
      baseVersion: 1,
      targetVersion: 2,
      mode: 'Recheck'
    });

    expect(secondRes.isSuccess).toBe(true);
    // Zero extra storage.local.get reads on subsequent calls
    expect(chromeMock.storage.local.get).toHaveBeenCalledTimes(hydrationGetCallCount);

    const secondMsg = sentMessages[1] as {
      readonly payload: {
        readonly disabledRules?: ReadonlyArray<string>;
        readonly maxSuggestionsPerDiagnostic?: number;
        readonly includeTelemetry?: boolean;
        readonly languageOptions?: Readonly<Record<string, string>>;
      };
    };

    expect(secondMsg.payload.disabledRules).toEqual(['UK_UA_CASE_SENTENCE_START']);
    expect(secondMsg.payload.maxSuggestionsPerDiagnostic).toBe(3);
    expect(secondMsg.payload.includeTelemetry).toBe(true);
    expect(secondMsg.payload.languageOptions?.enableDeepFuzzy).toBe('false');
  });

  it('returns structured failure envelope when chrome runtime context is unavailable', async () => {
    vi.stubGlobal('chrome', undefined);
    const res = await EngineClient.analyzeIncremental({
      sessionKey: 's-offline',
      baseVersion: 0,
      targetVersion: 1,
      mode: 'Full',
      fullText: 'Привіт.'
    });

    expect(res.isSuccess).toBe(false);
    expect(res.error?.code).toBe('Bridge.ContextError');
    expect(res.diagnostics).toEqual([]);
  });
});