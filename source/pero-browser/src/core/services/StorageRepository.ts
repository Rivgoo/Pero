import {
  ENGINE_LIMITS,
  LegacyStorageKeys,
  STORAGE_SCHEMA_VERSION,
  StorageKeys
} from '../../shared/config/constants';
import type {
  CatalogResponse,
  DiagnosticCategory,
  DiagnosticSeverity
} from '../../shared/contracts/engine.contracts';
import {
  DEFAULT_AUTO_EXCLUDE,
  DEFAULT_PREFERENCES,
  DEFAULT_RULE_PROFILE,
  DEFAULT_USER_LEXICON,
  type DisabledSiteRule,
  type MutedFieldRecord,
  type PeroCatalogCache,
  type PeroExclusions,
  type PeroPreferences,
  type PeroRuleProfile,
  type PeroStorageSnapshot,
  type PeroUserLexiconStorage,
  type PopoverThemeMode,
  type PopoverTriggerMode,
  type SiteRuleScope,
  type ThemeMode,
  type UnderlineColorMode
} from '../../shared/contracts/storage.contracts';
import { createSiteRule } from '../../shared/lib/url/siteMatcher';

export type StorageChangeMap = Readonly<Record<string, { oldValue?: unknown; newValue?: unknown }>>;

export interface StorageBackend {
  get(keys: string | string[] | null): Promise<Record<string, unknown>>;
  set(items: Record<string, unknown>): Promise<void>;
  remove(keys: string | string[]): Promise<void>;
  onChanged(listener: (changes: StorageChangeMap) => void): () => void;
}

const VALID_THEMES = new Set<ThemeMode>(['light', 'dark', 'system']);
const VALID_POPOVER_THEMES = new Set<PopoverThemeMode>(['auto-page', 'match-pero', 'light', 'dark']);
const VALID_POPOVER_TRIGGERS = new Set<PopoverTriggerMode>(['hover-and-click', 'click-only']);
const VALID_UNDERLINE_MODES = new Set<UnderlineColorMode>(['category', 'severity']);
const VALID_SEVERITIES = new Set<DiagnosticSeverity>(['Info', 'Warning', 'Error']);
const VALID_CATEGORIES = new Set<DiagnosticCategory>([
  'None',
  'Spelling',
  'Grammar',
  'Punctuation',
  'Typography',
  'Spacing',
  'Style',
  'Artifact',
  'Consistency'
]);

function createChromeStorageBackend(): StorageBackend {
  return {
    get: async (keys) => {
      if (typeof chrome === 'undefined' || !chrome.storage?.local) {
        return {};
      }
      return (await chrome.storage.local.get(keys)) as Record<string, unknown>;
    },
    set: async (items) => {
      if (typeof chrome === 'undefined' || !chrome.storage?.local) {
        return;
      }
      await chrome.storage.local.set(items);
    },
    remove: async (keys) => {
      if (typeof chrome === 'undefined' || !chrome.storage?.local) {
        return;
      }
      await chrome.storage.local.remove(keys);
    },
    onChanged: (listener) => {
      if (typeof chrome === 'undefined' || !chrome.storage?.onChanged) {
        return () => undefined;
      }
      const handler = (
        changes: Record<string, chrome.storage.StorageChange>,
        areaName: string
      ) => {
        if (areaName !== 'local') return;
        listener(changes);
      };
      chrome.storage.onChanged.addListener(handler);
      return () => chrome.storage.onChanged.removeListener(handler);
    }
  };
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function sanitizeStringArray(raw: unknown): string[] {
  if (!Array.isArray(raw)) return [];
  const seen = new Set<string>();
  const out: string[] = [];
  for (const item of raw) {
    if (typeof item !== 'string') continue;
    const trimmed = item.trim();
    if (trimmed.length === 0 || seen.has(trimmed)) continue;
    seen.add(trimmed);
    out.push(trimmed);
  }
  return out;
}

export function sanitizePreferences(raw: unknown): PeroPreferences {
  if (!isRecord(raw)) return { ...DEFAULT_PREFERENCES };

  const theme =
    typeof raw.theme === 'string' && VALID_THEMES.has(raw.theme as ThemeMode)
      ? (raw.theme as ThemeMode)
      : DEFAULT_PREFERENCES.theme;

  const popoverTheme =
    typeof raw.popoverTheme === 'string' &&
    VALID_POPOVER_THEMES.has(raw.popoverTheme as PopoverThemeMode)
      ? (raw.popoverTheme as PopoverThemeMode)
      : DEFAULT_PREFERENCES.popoverTheme;

  const popoverTrigger =
    typeof raw.popoverTrigger === 'string' &&
    VALID_POPOVER_TRIGGERS.has(raw.popoverTrigger as PopoverTriggerMode)
      ? (raw.popoverTrigger as PopoverTriggerMode)
      : DEFAULT_PREFERENCES.popoverTrigger;

  const underlineColorMode =
    typeof raw.underlineColorMode === 'string' &&
    VALID_UNDERLINE_MODES.has(raw.underlineColorMode as UnderlineColorMode)
      ? (raw.underlineColorMode as UnderlineColorMode)
      : DEFAULT_PREFERENCES.underlineColorMode;

  return {
    globalEnabled:
      typeof raw.globalEnabled === 'boolean' ? raw.globalEnabled : DEFAULT_PREFERENCES.globalEnabled,
    theme,
    popoverTheme,
    popoverTrigger,
    underlineColorMode,
    showFieldStatusPill:
      typeof raw.showFieldStatusPill === 'boolean'
        ? raw.showFieldStatusPill
        : DEFAULT_PREFERENCES.showFieldStatusPill,
    suppressNativeSpellcheck:
      typeof raw.suppressNativeSpellcheck === 'boolean'
        ? raw.suppressNativeSpellcheck
        : DEFAULT_PREFERENCES.suppressNativeSpellcheck,
    debugMode: typeof raw.debugMode === 'boolean' ? raw.debugMode : DEFAULT_PREFERENCES.debugMode
  };
}

export function sanitizeRuleProfile(raw: unknown): PeroRuleProfile {
  if (!isRecord(raw)) return { ...DEFAULT_RULE_PROFILE };

  const disabledRules = sanitizeStringArray(raw.disabledRules);
  const disabledCategories = sanitizeStringArray(raw.disabledCategories).filter((cat) =>
    VALID_CATEGORIES.has(cat as DiagnosticCategory)
  ) as DiagnosticCategory[];

  const severityOverrides: Record<string, DiagnosticSeverity> = {};
  if (isRecord(raw.severityOverrides)) {
    for (const [ruleId, severity] of Object.entries(raw.severityOverrides)) {
      if (
        ruleId.trim().length > 0 &&
        typeof severity === 'string' &&
        VALID_SEVERITIES.has(severity as DiagnosticSeverity)
      ) {
        severityOverrides[ruleId.trim()] = severity as DiagnosticSeverity;
      }
    }
  }

  const rawMax = typeof raw.maxSuggestionsPerDiagnostic === 'number'
    ? Math.round(raw.maxSuggestionsPerDiagnostic)
    : DEFAULT_RULE_PROFILE.maxSuggestionsPerDiagnostic;

  const maxSuggestionsPerDiagnostic = Math.max(
    ENGINE_LIMITS.MinSuggestions,
    Math.min(ENGINE_LIMITS.MaxSuggestions, rawMax)
  );

  return {
    disabledRules,
    disabledCategories,
    severityOverrides,
    maxSuggestionsPerDiagnostic,
    enableDeepFuzzy:
      typeof raw.enableDeepFuzzy === 'boolean'
        ? raw.enableDeepFuzzy
        : DEFAULT_RULE_PROFILE.enableDeepFuzzy
  };
}

export function sanitizeExclusions(raw: unknown): PeroExclusions {
  if (!isRecord(raw)) {
    return {
      disabledSites: [],
      mutedFields: [],
      autoExclude: { ...DEFAULT_AUTO_EXCLUDE }
    };
  }

  const disabledSites: DisabledSiteRule[] = [];
  if (Array.isArray(raw.disabledSites)) {
    const seenIds = new Set<string>();
    for (const entry of raw.disabledSites) {
      if (!isRecord(entry)) continue;
      if (
        typeof entry.id === 'string' &&
        typeof entry.pattern === 'string' &&
        (entry.scope === 'host' || entry.scope === 'domain') &&
        !seenIds.has(entry.id)
      ) {
        seenIds.add(entry.id);
        disabledSites.push({
          id: entry.id,
          pattern: entry.pattern,
          scope: entry.scope,
          createdAt: typeof entry.createdAt === 'string' ? entry.createdAt : new Date().toISOString()
        });
      }
    }
  }

  const mutedFields: MutedFieldRecord[] = [];
  if (Array.isArray(raw.mutedFields)) {
    const seenKeys = new Set<string>();
    for (const entry of raw.mutedFields) {
      if (!isRecord(entry)) continue;
      if (typeof entry.fingerprint === 'string' && typeof entry.hostname === 'string') {
        const key = `${entry.hostname}::${entry.fingerprint}`;
        if (seenKeys.has(key)) continue;
        seenKeys.add(key);
        mutedFields.push({
          fingerprint: entry.fingerprint,
          hostname: entry.hostname,
          label: typeof entry.label === 'string' && entry.label.trim().length > 0
            ? entry.label.trim()
            : entry.fingerprint,
          pathPrefix: typeof entry.pathPrefix === 'string' ? entry.pathPrefix : undefined,
          createdAt: typeof entry.createdAt === 'string' ? entry.createdAt : new Date().toISOString()
        });
      }
    }
  }

  const rawAuto = isRecord(raw.autoExclude) ? raw.autoExclude : {};
  return {
    disabledSites,
    mutedFields,
    autoExclude: {
      ignoreSearchInputs:
        typeof rawAuto.ignoreSearchInputs === 'boolean'
          ? rawAuto.ignoreSearchInputs
          : DEFAULT_AUTO_EXCLUDE.ignoreSearchInputs,
      respectSpellcheckFalse:
        typeof rawAuto.respectSpellcheckFalse === 'boolean'
          ? rawAuto.respectSpellcheckFalse
          : DEFAULT_AUTO_EXCLUDE.respectSpellcheckFalse,
      enableContentEditable:
        typeof rawAuto.enableContentEditable === 'boolean'
          ? rawAuto.enableContentEditable
          : DEFAULT_AUTO_EXCLUDE.enableContentEditable
    }
  };
}

export function sanitizeUserLexicon(raw: unknown): PeroUserLexiconStorage {
  if (!isRecord(raw)) {
    return { ...DEFAULT_USER_LEXICON };
  }

  const revision =
    typeof raw.revision === 'number' && Number.isFinite(raw.revision) && raw.revision >= 0
      ? Math.floor(raw.revision)
      : 0;

  return {
    revision,
    words: sanitizeStringArray(raw.words)
  };
}

export function sanitizeCatalogCache(raw: unknown): PeroCatalogCache | null {
  if (!isRecord(raw) || typeof raw.cachedAt !== 'string' || !isRecord(raw.catalog)) {
    return null;
  }

  const catalog = raw.catalog as unknown as CatalogResponse;
  if (typeof catalog.isSuccess !== 'boolean' || !Array.isArray(catalog.languages)) {
    return null;
  }

  return {
    cachedAt: raw.cachedAt,
    catalog
  };
}

export class StorageRepository {
  private readonly backend: StorageBackend;
  private migrationPromise: Promise<void> | null = null;

  constructor(backend?: StorageBackend) {
    this.backend = backend ?? createChromeStorageBackend();
  }

  async ensureMigrated(): Promise<void> {
    if (!this.migrationPromise) {
      this.migrationPromise = this.runMigrationIfNeeded().catch((error: unknown) => {
        this.migrationPromise = null;
        throw error;
      });
    }
    return this.migrationPromise;
  }

  async readSnapshot(): Promise<PeroStorageSnapshot> {
    await this.ensureMigrated();
    const raw = await this.backend.get([
      StorageKeys.SchemaVersion,
      StorageKeys.Preferences,
      StorageKeys.RuleProfile,
      StorageKeys.Exclusions,
      StorageKeys.UserLexicon,
      StorageKeys.CatalogCache
    ]);

    return {
      schemaVersion: STORAGE_SCHEMA_VERSION,
      preferences: sanitizePreferences(raw[StorageKeys.Preferences]),
      ruleProfile: sanitizeRuleProfile(raw[StorageKeys.RuleProfile]),
      exclusions: sanitizeExclusions(raw[StorageKeys.Exclusions]),
      userLexicon: sanitizeUserLexicon(raw[StorageKeys.UserLexicon]),
      catalogCache: sanitizeCatalogCache(raw[StorageKeys.CatalogCache])
    };
  }

  async getPreferences(): Promise<PeroPreferences> {
    await this.ensureMigrated();
    const raw = await this.backend.get(StorageKeys.Preferences);
    return sanitizePreferences(raw[StorageKeys.Preferences]);
  }

  async updatePreferences(patch: Partial<PeroPreferences>): Promise<PeroPreferences> {
    const current = await this.getPreferences();
    const next = sanitizePreferences({ ...current, ...patch });
    await this.backend.set({ [StorageKeys.Preferences]: next });
    return next;
  }

  async getRuleProfile(): Promise<PeroRuleProfile> {
    await this.ensureMigrated();
    const raw = await this.backend.get(StorageKeys.RuleProfile);
    return sanitizeRuleProfile(raw[StorageKeys.RuleProfile]);
  }

  async updateRuleProfile(patch: Partial<PeroRuleProfile>): Promise<PeroRuleProfile> {
    const current = await this.getRuleProfile();
    const next = sanitizeRuleProfile({ ...current, ...patch });
    await this.backend.set({ [StorageKeys.RuleProfile]: next });
    return next;
  }

  async resetRuleProfile(): Promise<PeroRuleProfile> {
    const fresh: PeroRuleProfile = {
      ...DEFAULT_RULE_PROFILE,
      disabledRules: [],
      disabledCategories: [],
      severityOverrides: {}
    };
    await this.backend.set({ [StorageKeys.RuleProfile]: fresh });
    return fresh;
  }

  async getExclusions(): Promise<PeroExclusions> {
    await this.ensureMigrated();
    const raw = await this.backend.get(StorageKeys.Exclusions);
    return sanitizeExclusions(raw[StorageKeys.Exclusions]);
  }

  async updateExclusions(patch: Partial<PeroExclusions>): Promise<PeroExclusions> {
    const current = await this.getExclusions();
    const next = sanitizeExclusions({
      ...current,
      ...patch,
      autoExclude: patch.autoExclude
        ? { ...current.autoExclude, ...patch.autoExclude }
        : current.autoExclude
    });
    await this.backend.set({ [StorageKeys.Exclusions]: next });
    return next;
  }

  async toggleSiteDisabled(
    rawHostname: string,
    disable: boolean,
    scope: SiteRuleScope = 'host'
  ): Promise<PeroExclusions> {
    const rule = createSiteRule(rawHostname, scope);
    const current = await this.getExclusions();
    if (!rule) return current;

    let nextSites: ReadonlyArray<DisabledSiteRule>;
    if (disable) {
      const exists = current.disabledSites.some((s) => s.id === rule.id);
      nextSites = exists ? current.disabledSites : [...current.disabledSites, rule];
    } else {
      nextSites = current.disabledSites.filter(
        (s) => s.id !== rule.id && s.pattern !== rule.pattern
      );
    }

    return this.updateExclusions({ disabledSites: nextSites });
  }

  async addMutedField(record: Omit<MutedFieldRecord, 'createdAt'>): Promise<PeroExclusions> {
    const current = await this.getExclusions();
    const exists = current.mutedFields.some(
      (f) => f.hostname === record.hostname && f.fingerprint === record.fingerprint
    );
    if (exists) return current;

    const nextField: MutedFieldRecord = {
      ...record,
      createdAt: new Date().toISOString()
    };
    return this.updateExclusions({
      mutedFields: [...current.mutedFields, nextField]
    });
  }

  async removeMutedField(hostname: string, fingerprint: string): Promise<PeroExclusions> {
    const current = await this.getExclusions();
    return this.updateExclusions({
      mutedFields: current.mutedFields.filter(
        (f) => !(f.hostname === hostname && f.fingerprint === fingerprint)
      )
    });
  }

  async clearMutedFieldsForHost(hostname?: string): Promise<PeroExclusions> {
    const current = await this.getExclusions();
    const remaining = hostname
      ? current.mutedFields.filter((f) => f.hostname !== hostname)
      : [];
    return this.updateExclusions({ mutedFields: remaining });
  }

  async getUserLexicon(): Promise<PeroUserLexiconStorage> {
    await this.ensureMigrated();
    const raw = await this.backend.get(StorageKeys.UserLexicon);
    return sanitizeUserLexicon(raw[StorageKeys.UserLexicon]);
  }

  async setUserLexiconWords(words: ReadonlyArray<string>): Promise<PeroUserLexiconStorage> {
    const current = await this.getUserLexicon();
    const cleaned = dedupeUkrainianWords(words);
    const next: PeroUserLexiconStorage = {
      revision: current.revision + 1,
      words: cleaned
    };
    await this.backend.set({ [StorageKeys.UserLexicon]: next });
    return next;
  }

  async addUserLexiconWord(word: string): Promise<{
    readonly added: boolean;
    readonly lexicon: PeroUserLexiconStorage;
  }> {
    const trimmed = word.trim();
    const current = await this.getUserLexicon();
    if (!trimmed || trimmed.length > ENGINE_LIMITS.MaxUserLexiconWordLength) {
      return { added: false, lexicon: current };
    }

    const exists = current.words.some(
      (existing) => existing.localeCompare(trimmed, 'uk', { sensitivity: 'accent' }) === 0
    );
    if (exists) {
      return { added: false, lexicon: current };
    }

    const next: PeroUserLexiconStorage = {
      revision: current.revision + 1,
      words: [...current.words, trimmed]
    };
    await this.backend.set({ [StorageKeys.UserLexicon]: next });
    return { added: true, lexicon: next };
  }

  async removeUserLexiconWord(word: string): Promise<PeroUserLexiconStorage> {
    const current = await this.getUserLexicon();
    const filtered = current.words.filter((existing) => existing !== word);
    if (filtered.length === current.words.length) {
      return current;
    }

    const next: PeroUserLexiconStorage = {
      revision: current.revision + 1,
      words: filtered
    };
    await this.backend.set({ [StorageKeys.UserLexicon]: next });
    return next;
  }

  async getCatalogCache(): Promise<PeroCatalogCache | null> {
    const raw = await this.backend.get(StorageKeys.CatalogCache);
    return sanitizeCatalogCache(raw[StorageKeys.CatalogCache]);
  }

  async setCatalogCache(catalog: CatalogResponse): Promise<void> {
    const payload: PeroCatalogCache = {
      cachedAt: new Date().toISOString(),
      catalog
    };
    await this.backend.set({ [StorageKeys.CatalogCache]: payload });
  }

  subscribe(listener: (changes: StorageChangeMap) => void): () => void {
    return this.backend.onChanged(listener);
  }

  private async runMigrationIfNeeded(): Promise<void> {
    const existing = await this.backend.get([
      StorageKeys.SchemaVersion,
      StorageKeys.Preferences,
      StorageKeys.RuleProfile,
      StorageKeys.Exclusions,
      StorageKeys.UserLexicon,
      LegacyStorageKeys.DebugMode,
      LegacyStorageKeys.DisabledRules,
      LegacyStorageKeys.UserLexicon
    ]);

    if (existing[StorageKeys.SchemaVersion] === STORAGE_SCHEMA_VERSION) {
      return;
    }

    const legacyDebug = Boolean(existing[LegacyStorageKeys.DebugMode]);
    const legacyDisabledRules = sanitizeStringArray(existing[LegacyStorageKeys.DisabledRules]);
    const legacyWords = dedupeUkrainianWords(sanitizeStringArray(existing[LegacyStorageKeys.UserLexicon]));

    const preferences = existing[StorageKeys.Preferences]
      ? sanitizePreferences(existing[StorageKeys.Preferences])
      : sanitizePreferences({ ...DEFAULT_PREFERENCES, debugMode: legacyDebug });

    const ruleProfile = existing[StorageKeys.RuleProfile]
      ? sanitizeRuleProfile(existing[StorageKeys.RuleProfile])
      : sanitizeRuleProfile({ ...DEFAULT_RULE_PROFILE, disabledRules: legacyDisabledRules });

    const exclusions = sanitizeExclusions(existing[StorageKeys.Exclusions]);

    const userLexicon = existing[StorageKeys.UserLexicon]
      ? sanitizeUserLexicon(existing[StorageKeys.UserLexicon])
      : {
          revision: legacyWords.length > 0 ? 1 : 0,
          words: legacyWords
        };

    await this.backend.set({
      [StorageKeys.SchemaVersion]: STORAGE_SCHEMA_VERSION,
      [StorageKeys.Preferences]: preferences,
      [StorageKeys.RuleProfile]: ruleProfile,
      [StorageKeys.Exclusions]: exclusions,
      [StorageKeys.UserLexicon]: userLexicon
    });

    const keysToRemove: string[] = [];
    if (LegacyStorageKeys.DebugMode in existing) keysToRemove.push(LegacyStorageKeys.DebugMode);
    if (LegacyStorageKeys.DisabledRules in existing) keysToRemove.push(LegacyStorageKeys.DisabledRules);
    if (LegacyStorageKeys.UserLexicon in existing) keysToRemove.push(LegacyStorageKeys.UserLexicon);

    if (keysToRemove.length > 0) {
      await this.backend.remove(keysToRemove);
    }
  }
}

function dedupeUkrainianWords(words: ReadonlyArray<string>): string[] {
  const result: string[] = [];
  for (const raw of words) {
    const trimmed = raw.trim();
    if (!trimmed || trimmed.length > ENGINE_LIMITS.MaxUserLexiconWordLength) {
      continue;
    }
    const alreadyPresent = result.some(
      (existing) => existing.localeCompare(trimmed, 'uk', { sensitivity: 'accent' }) === 0
    );
    if (!alreadyPresent) {
      result.push(trimmed);
    }
  }
  return result;
}

export const storageRepository = new StorageRepository();
