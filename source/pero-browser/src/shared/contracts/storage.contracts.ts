import type {
  CatalogResponse,
  DiagnosticCategory,
  DiagnosticSeverity
} from './engine.contracts';

export type ThemeMode = 'light' | 'dark' | 'system';
export type ResolvedTheme = 'light' | 'dark';
export type PopoverThemeMode = 'match-pero' | 'auto-page' | 'light' | 'dark';
export type PopoverTriggerMode = 'hover-and-click' | 'click-only';
export type UnderlineColorMode = 'category' | 'severity';
export type SiteRuleScope = 'host' | 'domain';

export interface DisabledSiteRule {
  readonly id: string;
  readonly pattern: string;
  readonly scope: SiteRuleScope;
  readonly createdAt: string;
}

export interface MutedFieldRecord {
  readonly fingerprint: string;
  readonly hostname: string;
  readonly label: string;
  readonly pathPrefix?: string;
  readonly createdAt: string;
}

export interface AutoExcludeConfig {
  readonly ignoreSearchInputs: boolean;
  readonly respectSpellcheckFalse: boolean;
  readonly enableContentEditable: boolean;
}

export interface PeroPreferences {
  readonly globalEnabled: boolean;
  readonly theme: ThemeMode;
  readonly popoverTheme: PopoverThemeMode;
  readonly popoverTrigger: PopoverTriggerMode;
  readonly underlineColorMode: UnderlineColorMode;
  readonly showFieldStatusPill: boolean;
  readonly suppressNativeSpellcheck: boolean;
  readonly debugMode: boolean;
}

export interface PeroRuleProfile {
  readonly disabledRules: ReadonlyArray<string>;
  readonly disabledCategories: ReadonlyArray<DiagnosticCategory>;
  readonly severityOverrides: Readonly<Record<string, DiagnosticSeverity>>;
  readonly maxSuggestionsPerDiagnostic: number;
  readonly enableDeepFuzzy: boolean;
}

export interface PeroExclusions {
  readonly disabledSites: ReadonlyArray<DisabledSiteRule>;
  readonly mutedFields: ReadonlyArray<MutedFieldRecord>;
  readonly autoExclude: AutoExcludeConfig;
}

export interface PeroUserLexiconStorage {
  readonly revision: number;
  readonly words: ReadonlyArray<string>;
}

export interface PeroCatalogCache {
  readonly cachedAt: string;
  readonly catalog: CatalogResponse;
}

export interface PeroStorageSnapshot {
  readonly schemaVersion: number;
  readonly preferences: PeroPreferences;
  readonly ruleProfile: PeroRuleProfile;
  readonly exclusions: PeroExclusions;
  readonly userLexicon: PeroUserLexiconStorage;
  readonly catalogCache: PeroCatalogCache | null;
}

export const DEFAULT_PREFERENCES: PeroPreferences = {
  globalEnabled: true,
  theme: 'system',
  popoverTheme: 'match-pero',
  popoverTrigger: 'hover-and-click',
  underlineColorMode: 'category',
  showFieldStatusPill: true,
  suppressNativeSpellcheck: true,
  debugMode: false
};

export const DEFAULT_RULE_PROFILE: PeroRuleProfile = {
  disabledRules: [],
  disabledCategories: [],
  severityOverrides: {},
  maxSuggestionsPerDiagnostic: 5,
  enableDeepFuzzy: true
};

export const DEFAULT_AUTO_EXCLUDE: AutoExcludeConfig = {
  ignoreSearchInputs: true,
  respectSpellcheckFalse: true,
  enableContentEditable: true
};

export const DEFAULT_EXCLUSIONS: PeroExclusions = {
  disabledSites: [],
  mutedFields: [],
  autoExclude: DEFAULT_AUTO_EXCLUDE
};

export const DEFAULT_USER_LEXICON: PeroUserLexiconStorage = {
  revision: 0,
  words: []
};
