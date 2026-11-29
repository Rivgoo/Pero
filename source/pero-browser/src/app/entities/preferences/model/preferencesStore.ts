import { create } from 'zustand';
import { EngineClient } from '@core/services/EngineClient';
import {
  sanitizeExclusions,
  sanitizePreferences,
  sanitizeRuleProfile,
  sanitizeUserLexicon,
  storageRepository
} from '@core/services/StorageRepository';
import { applyThemeToDocument } from '@core/services/ThemeService';
import { StorageKeys } from '@shared/config/constants';
import type {
  DiagnosticCategory,
  DiagnosticSeverity
} from '@shared/contracts/engine.contracts';
import {
  DEFAULT_EXCLUSIONS,
  DEFAULT_PREFERENCES,
  DEFAULT_RULE_PROFILE,
  DEFAULT_USER_LEXICON,
  type PeroExclusions,
  type PeroPreferences,
  type PeroRuleProfile,
  type PeroUserLexiconStorage,
  type SiteRuleScope
} from '@shared/contracts/storage.contracts';

export interface PreferencesState {
  readonly hydrated: boolean;
  readonly preferences: PeroPreferences;
  readonly ruleProfile: PeroRuleProfile;
  readonly exclusions: PeroExclusions;
  readonly userLexicon: PeroUserLexiconStorage;

  hydrate: () => Promise<void>;
  subscribeStorage: () => () => void;
  updatePreferences: (patch: Partial<PeroPreferences>) => Promise<void>;
  updateRuleProfile: (patch: Partial<PeroRuleProfile>) => Promise<void>;
  toggleRule: (ruleId: string, enabled: boolean) => Promise<void>;
  toggleCategory: (category: DiagnosticCategory, enabled: boolean) => Promise<void>;
  setRuleSeverity: (ruleId: string, severity: DiagnosticSeverity | 'Default') => Promise<void>;
  resetRuleProfile: () => Promise<void>;
  updateExclusions: (patch: Partial<PeroExclusions>) => Promise<void>;
  toggleSiteDisabled: (pattern: string, disable: boolean, scope?: SiteRuleScope) => Promise<void>;
  removeMutedField: (hostname: string, fingerprint: string) => Promise<void>;
  clearMutedFields: (hostname?: string) => Promise<void>;
  addUserWord: (word: string) => Promise<boolean>;
  removeUserWord: (word: string) => Promise<void>;
  replaceUserWords: (words: ReadonlyArray<string>) => Promise<void>;
}

export const usePreferencesStore = create<PreferencesState>((set, get) => ({
  hydrated: false,
  preferences: DEFAULT_PREFERENCES,
  ruleProfile: DEFAULT_RULE_PROFILE,
  exclusions: DEFAULT_EXCLUSIONS,
  userLexicon: DEFAULT_USER_LEXICON,

  hydrate: async () => {
    const snapshot = await storageRepository.readSnapshot();
    applyThemeToDocument(snapshot.preferences.theme);
    set({
      hydrated: true,
      preferences: snapshot.preferences,
      ruleProfile: snapshot.ruleProfile,
      exclusions: snapshot.exclusions,
      userLexicon: snapshot.userLexicon
    });
  },

  subscribeStorage: () =>
    storageRepository.subscribe((changes) => {
      const next: Partial<PreferencesState> = {};

      const prefChange = changes[StorageKeys.Preferences];
      if (prefChange?.newValue !== undefined) {
        const prefs = sanitizePreferences(prefChange.newValue);
        applyThemeToDocument(prefs.theme);
        (next as { preferences?: PeroPreferences }).preferences = prefs;
      }

      const ruleChange = changes[StorageKeys.RuleProfile];
      if (ruleChange?.newValue !== undefined) {
        (next as { ruleProfile?: PeroRuleProfile }).ruleProfile = sanitizeRuleProfile(
          ruleChange.newValue
        );
      }

      const exclChange = changes[StorageKeys.Exclusions];
      if (exclChange?.newValue !== undefined) {
        (next as { exclusions?: PeroExclusions }).exclusions = sanitizeExclusions(
          exclChange.newValue
        );
      }

      const lexChange = changes[StorageKeys.UserLexicon];
      if (lexChange?.newValue !== undefined) {
        (next as { userLexicon?: PeroUserLexiconStorage }).userLexicon = sanitizeUserLexicon(
          lexChange.newValue
        );
      }

      if (Object.keys(next).length > 0) {
        set(next);
      }
    }),

  updatePreferences: async (patch) => {
    const updated = await storageRepository.updatePreferences(patch);
    if (patch.theme !== undefined) {
      applyThemeToDocument(updated.theme);
    }
    set({ preferences: updated });
  },

  updateRuleProfile: async (patch) => {
    const updated = await storageRepository.updateRuleProfile(patch);
    set({ ruleProfile: updated });
  },

  toggleRule: async (ruleId, enabled) => {
    const current = new Set(get().ruleProfile.disabledRules);
    if (enabled) current.delete(ruleId);
    else current.add(ruleId);
    const updated = await storageRepository.updateRuleProfile({
      disabledRules: Array.from(current)
    });
    set({ ruleProfile: updated });
  },

  toggleCategory: async (category, enabled) => {
    const current = new Set(get().ruleProfile.disabledCategories);
    if (enabled) current.delete(category);
    else current.add(category);
    const updated = await storageRepository.updateRuleProfile({
      disabledCategories: Array.from(current)
    });
    set({ ruleProfile: updated });
  },

  setRuleSeverity: async (ruleId, severity) => {
    const nextOverrides: Record<string, DiagnosticSeverity> = {
      ...get().ruleProfile.severityOverrides
    };
    if (severity === 'Default') {
      delete nextOverrides[ruleId];
    } else {
      nextOverrides[ruleId] = severity;
    }
    const updated = await storageRepository.updateRuleProfile({
      severityOverrides: nextOverrides
    });
    set({ ruleProfile: updated });
  },

  resetRuleProfile: async () => {
    const reset = await storageRepository.resetRuleProfile();
    set({ ruleProfile: reset });
  },

  updateExclusions: async (patch) => {
    const updated = await storageRepository.updateExclusions(patch);
    set({ exclusions: updated });
  },

  toggleSiteDisabled: async (pattern, disable, scope = 'host') => {
    const updated = await storageRepository.toggleSiteDisabled(pattern, disable, scope);
    set({ exclusions: updated });
  },

  removeMutedField: async (hostname, fingerprint) => {
    const updated = await storageRepository.removeMutedField(hostname, fingerprint);
    set({ exclusions: updated });
  },

  clearMutedFields: async (hostname) => {
    const updated = await storageRepository.clearMutedFieldsForHost(hostname);
    set({ exclusions: updated });
  },

  addUserWord: async (word) => {
    const { added, lexicon } = await storageRepository.addUserLexiconWord(word);
    if (!added) return false;
    set({ userLexicon: lexicon });
    await EngineClient.updateUserLexicon(lexicon.words, 'ReplaceAll', undefined, lexicon.revision);
    return true;
  },

  removeUserWord: async (word) => {
    const lexicon = await storageRepository.removeUserLexiconWord(word);
    set({ userLexicon: lexicon });
    await EngineClient.updateUserLexicon(lexicon.words, 'ReplaceAll', undefined, lexicon.revision);
  },

  replaceUserWords: async (words) => {
    const lexicon = await storageRepository.setUserLexiconWords(words);
    set({ userLexicon: lexicon });
    await EngineClient.updateUserLexicon(lexicon.words, 'ReplaceAll', undefined, lexicon.revision);
  }
}));
