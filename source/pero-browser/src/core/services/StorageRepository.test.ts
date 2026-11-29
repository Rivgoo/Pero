import { describe, expect, it } from 'vitest';
import {
  LegacyStorageKeys,
  STORAGE_SCHEMA_VERSION,
  StorageKeys
} from '../../shared/config/constants';
import {
  StorageRepository,
  type StorageBackend,
  type StorageChangeMap
} from './StorageRepository';

function createMemoryStorageBackend(initial: Record<string, unknown> = {}): {
  backend: StorageBackend;
  store: Map<string, unknown>;
} {
  const store = new Map<string, unknown>(Object.entries(initial));
  const listeners = new Set<(changes: StorageChangeMap) => void>();

  const backend: StorageBackend = {
    async get(keys) {
      if (keys === null) {
        return Object.fromEntries(store.entries());
      }
      const keyList = Array.isArray(keys) ? keys : [keys];
      const out: Record<string, unknown> = {};
      for (const k of keyList) {
        if (store.has(k)) {
          out[k] = store.get(k);
        }
      }
      return out;
    },
    async set(items) {
      const changes: Record<string, { oldValue?: unknown; newValue?: unknown }> = {};
      for (const [k, v] of Object.entries(items)) {
        changes[k] = { oldValue: store.get(k), newValue: v };
        store.set(k, v);
      }
      for (const listener of listeners) {
        listener(changes);
      }
    },
    async remove(keys) {
      const keyList = Array.isArray(keys) ? keys : [keys];
      for (const k of keyList) {
        store.delete(k);
      }
    },
    onChanged(listener) {
      listeners.add(listener);
      return () => listeners.delete(listener);
    }
  };

  return { backend, store };
}

describe('StorageRepository', () => {
  it('migrates legacy v1 keys non-destructively into Storage Schema v2 and cleans old keys', async () => {
    const { backend, store } = createMemoryStorageBackend({
      [LegacyStorageKeys.DebugMode]: true,
      [LegacyStorageKeys.DisabledRules]: ['UK_UA_CASE_SENTENCE_START', '  '],
      [LegacyStorageKeys.UserLexicon]: ['Docker', 'Петренко', 'docker']
    });

    const repo = new StorageRepository(backend);
    const snapshot = await repo.readSnapshot();

    expect(snapshot.schemaVersion).toBe(STORAGE_SCHEMA_VERSION);
    expect(snapshot.preferences.debugMode).toBe(true);
    expect(snapshot.preferences.globalEnabled).toBe(true);
    expect(snapshot.ruleProfile.disabledRules).toEqual(['UK_UA_CASE_SENTENCE_START']);
    expect(snapshot.userLexicon.words).toEqual(['Docker', 'Петренко']);
    expect(snapshot.userLexicon.revision).toBe(1);

    expect(store.has(LegacyStorageKeys.DebugMode)).toBe(false);
    expect(store.has(LegacyStorageKeys.DisabledRules)).toBe(false);
    expect(store.has(LegacyStorageKeys.UserLexicon)).toBe(false);
  });

  it('increments UserLexicon revision monotonically and deduplicates Ukrainian accent-sensitive duplicates', async () => {
    const { backend } = createMemoryStorageBackend();
    const repo = new StorageRepository(backend);

    const first = await repo.addUserLexiconWord('Kubernetes');
    expect(first.added).toBe(true);
    expect(first.lexicon.revision).toBe(1);
    expect(first.lexicon.words).toEqual(['Kubernetes']);

    const duplicate = await repo.addUserLexiconWord('kubernetes');
    expect(duplicate.added).toBe(false);
    expect(duplicate.lexicon.revision).toBe(1);

    const afterRemove = await repo.removeUserLexiconWord('Kubernetes');
    expect(afterRemove.revision).toBe(2);
    expect(afterRemove.words).toEqual([]);
  });

  it('manages disabled site rules and muted field records cleanly', async () => {
    const { backend } = createMemoryStorageBackend();
    const repo = new StorageRepository(backend);

    await repo.toggleSiteDisabled('https://Docs.Google.com/doc/1', true, 'host');
    await repo.addMutedField({
      hostname: 'github.com',
      fingerprint: 'id:textarea:issue-body',
      label: 'textarea#issue-body'
    });

    const exclusions = await repo.getExclusions();
    expect(exclusions.disabledSites).toHaveLength(1);
    expect(exclusions.disabledSites[0]?.pattern).toBe('docs.google.com');
    expect(exclusions.mutedFields).toHaveLength(1);

    await repo.toggleSiteDisabled('docs.google.com', false, 'host');
    await repo.removeMutedField('github.com', 'id:textarea:issue-body');

    const cleaned = await repo.getExclusions();
    expect(cleaned.disabledSites).toHaveLength(0);
    expect(cleaned.mutedFields).toHaveLength(0);
  });

  it('recovers gracefully from corrupted storage payloads', async () => {
    const { backend } = createMemoryStorageBackend({
      [StorageKeys.SchemaVersion]: STORAGE_SCHEMA_VERSION,
      [StorageKeys.Preferences]: { theme: 'neon-pink', globalEnabled: 'yes' },
      [StorageKeys.RuleProfile]: { maxSuggestionsPerDiagnostic: 999, severityOverrides: { A: 'Fatal' } }
    });

    const repo = new StorageRepository(backend);
    const snapshot = await repo.readSnapshot();

    expect(snapshot.preferences.theme).toBe('system');
    expect(snapshot.preferences.globalEnabled).toBe(true);
    expect(snapshot.ruleProfile.maxSuggestionsPerDiagnostic).toBe(10);
    expect(snapshot.ruleProfile.severityOverrides).toEqual({});
  });
});
