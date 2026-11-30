export const DefaultLanguageCode = 'uk-UA' as const;

export const STORAGE_SCHEMA_VERSION = 2 as const;

export const StorageKeys = {
  SchemaVersion: 'pero_schema_version',
  Preferences: 'pero_preferences',
  RuleProfile: 'pero_rule_profile',
  Exclusions: 'pero_exclusions',
  UserLexicon: 'pero_user_lexicon_v2',
  CatalogCache: 'pero_catalog_cache'
} as const;

export const LegacyStorageKeys = {
  DebugMode: 'pero_debug_mode',
  DisabledRules: 'pero_disabled_rules',
  UserLexicon: 'pero_user_lexicon'
} as const;

export const THEME_CACHE_KEY = 'pero_theme_cache' as const;
export const SIDEBAR_COLLAPSED_STORAGE_KEY = 'pero_sidebar_collapsed' as const;

export const OFFSCREEN_IDLE_ALARM_NAME = 'pero-offscreen-idle-shutdown' as const;
export const OFFSCREEN_IDLE_DELAY_MINUTES = 5 as const;
export const OFFSCREEN_DOCUMENT_PATH = 'src/offscreen/index.html' as const;

export const ENGINE_LIMITS = {
  MinSuggestions: 1,
  MaxSuggestions: 10,
  DefaultSuggestions: 5,
  MaxDocumentChars: 500_000,
  IncrementalTimeBudgetMs: 35,
  DeltaResyncMaxRatio: 0.5,
  MaxUserLexiconWordLength: 128
} as const;
