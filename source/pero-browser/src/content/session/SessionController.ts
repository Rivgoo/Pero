import { EngineClient } from '../../core/services/EngineClient';
import {
  sanitizeExclusions,
  sanitizePreferences,
  storageRepository
} from '../../core/services/StorageRepository';
import { StorageKeys } from '../../shared/config/constants';
import type { TabPageStateResponse } from '../../shared/contracts/messages.contracts';
import {
  DEFAULT_EXCLUSIONS,
  DEFAULT_PREFERENCES,
  type PeroExclusions,
  type PeroPreferences
} from '../../shared/contracts/storage.contracts';
import { extractHostname, isSiteDisabled } from '../../shared/lib/url/siteMatcher';
import { classifyElementEligibility } from '../eligibility/FieldEligibilityClassifier';
import { computeFieldFingerprint } from '../eligibility/FieldFingerprint';
import { ShadowHostManager } from '../ui/ShadowHostManager';
import { WritingSession } from './WritingSession';

/**
 * Document-level coordinator enforcing the 4-Tier Activation Model:
 *   Tier 1: Global Master Switch
 *   Tier 2: Site / Domain Governance
 *   Tier 3: Automatic Sensitive/Non-Prose Field Classifier
 *   Tier 4: Per-Field Session & Persisted Muting
 */
export class SessionController {
  private readonly hostname: string;
  private preferences: PeroPreferences = DEFAULT_PREFERENCES;
  private exclusions: PeroExclusions = DEFAULT_EXCLUSIONS;

  private activeSession: WritingSession | null = null;
  private activeElement: HTMLElement | null = null;
  private sessionMutedElements = new WeakSet<HTMLElement>();
  private sessionMutedCount = 0;

  private unsubStorage: (() => void) | null = null;

  constructor() {
    this.hostname = extractHostname(window.location.href) ?? window.location.hostname.toLowerCase();
  }

  async initialize(): Promise<void> {
    try {
      const snapshot = await storageRepository.readSnapshot();
      this.preferences = snapshot.preferences;
      this.exclusions = snapshot.exclusions;
    } catch (error: unknown) {
      console.warn('Pero: Failed to load storage snapshot in content script:', error);
    }

    document.addEventListener('focusin', this.handleFocusIn, true);
    this.unsubStorage = storageRepository.subscribe((changes) => {
      this.handleStorageChange(changes);
    });

    if (document.activeElement instanceof HTMLElement) {
      this.tryAttachElement(document.activeElement);
    }
  }

  getPageState(): TabPageStateResponse {
    const persistedMutedForHost = this.exclusions.mutedFields.filter(
      (f) => f.hostname === this.hostname
    ).length;

    return {
      hostname: this.hostname,
      isActive:
        this.preferences.globalEnabled &&
        !isSiteDisabled(this.hostname, this.exclusions.disabledSites),
      activeFieldCount: this.activeSession ? 1 : 0,
      sessionMutedFieldCount: this.sessionMutedCount,
      persistedMutedFieldCount: persistedMutedForHost,
      activeErrorCount: this.activeSession?.getErrorCount() ?? 0
    };
  }

  async restoreMutedFields(): Promise<void> {
    this.sessionMutedElements = new WeakSet<HTMLElement>();
    this.sessionMutedCount = 0;
    this.exclusions = await storageRepository.clearMutedFieldsForHost(this.hostname);

    if (document.activeElement instanceof HTMLElement) {
      this.tryAttachElement(document.activeElement);
    }
  }

  destroy(): void {
    document.removeEventListener('focusin', this.handleFocusIn, true);
    this.unsubStorage?.();
    this.teardownActiveSession();
  }

  private handleFocusIn = (event: FocusEvent): void => {
    // Regression guard B-01: NEVER tear down active session when clicking buttons inside Pero Shadow UI
    if (ShadowHostManager.getInstance().containsEvent(event)) {
      return;
    }

    const target = event.target;
    if (!(target instanceof HTMLElement)) {
      return;
    }

    const editingHost = this.resolveFocusHost(target);
    if (!editingHost) {
      this.teardownActiveSession();
      return;
    }

    if (this.activeSession && editingHost === this.activeElement) {
      return;
    }

    this.teardownActiveSession();
    this.tryAttachElement(editingHost);
  };

  private resolveFocusHost(target: HTMLElement): HTMLElement | null {
    if (target.tagName === 'TEXTAREA' || target.tagName === 'INPUT') {
      return target;
    }

    if (target.isContentEditable) {
      let host: HTMLElement = target;
      while (host.parentElement?.isContentEditable) {
        host = host.parentElement;
      }
      return host;
    }

    return null;
  }

  private tryAttachElement(element: HTMLElement): void {
    // Tier 1: Global toggle
    if (!this.preferences.globalEnabled) {
      return;
    }

    // Tier 2: Site governance
    if (isSiteDisabled(this.hostname, this.exclusions.disabledSites)) {
      return;
    }

    // Tier 3: Automatic sensitive/non-prose classifier
    const eligibility = classifyElementEligibility(element, this.exclusions.autoExclude);
    if (!eligibility.eligible) {
      return;
    }

    // Tier 4: Per-field user muting
    if (this.sessionMutedElements.has(element)) {
      return;
    }

    const fp = computeFieldFingerprint(element);
    const isPersistedMuted = this.exclusions.mutedFields.some(
      (record) => record.hostname === this.hostname && record.fingerprint === fp.fingerprint
    );
    if (isPersistedMuted) {
      return;
    }

    this.activeElement = element;
    this.activeSession = new WritingSession(element, eligibility.kind, this.preferences, {
      hostname: this.hostname,
      onMuteFieldSession: () => {
        if (!this.sessionMutedElements.has(element)) {
          this.sessionMutedElements.add(element);
          this.sessionMutedCount++;
        }
        this.teardownActiveSession();
      },
      onMuteFieldPersistent: () => {
        this.teardownActiveSession();
        void storageRepository.addMutedField({
          hostname: this.hostname,
          fingerprint: fp.fingerprint,
          label: fp.label
        });
      },
      onDisableSite: () => {
        this.teardownActiveSession();
        void storageRepository.toggleSiteDisabled(this.hostname, true, 'host');
      }
    });
  }

  private handleStorageChange(
    changes: Readonly<Record<string, { oldValue?: unknown; newValue?: unknown }>>
  ): void {
    // Ensure EngineClient's in-memory profile/preferences cache updates BEFORE triggering any recheck
    EngineClient.applyStorageChanges(changes);

    const prefChange = changes[StorageKeys.Preferences];
    if (prefChange?.newValue !== undefined) {
      this.preferences = sanitizePreferences(prefChange.newValue);
      if (!this.preferences.globalEnabled) {
        this.teardownActiveSession();
      } else if (this.activeSession) {
        this.activeSession.updatePreferences(this.preferences);
      } else if (document.activeElement instanceof HTMLElement) {
        const host = this.resolveFocusHost(document.activeElement);
        if (host) this.tryAttachElement(host);
      }
    }

    const exclChange = changes[StorageKeys.Exclusions];
    if (exclChange?.newValue !== undefined) {
      this.exclusions = sanitizeExclusions(exclChange.newValue);
      if (isSiteDisabled(this.hostname, this.exclusions.disabledSites)) {
        this.teardownActiveSession();
      } else if (this.activeElement) {
        const fp = computeFieldFingerprint(this.activeElement);
        const mutedNow = this.exclusions.mutedFields.some(
          (f) => f.hostname === this.hostname && f.fingerprint === fp.fingerprint
        );
        if (mutedNow) {
          this.teardownActiveSession();
        }
      } else if (document.activeElement instanceof HTMLElement) {
        const host = this.resolveFocusHost(document.activeElement);
        if (host) this.tryAttachElement(host);
      }
    }

    const ruleChange = changes[StorageKeys.RuleProfile];
    const lexChange = changes[StorageKeys.UserLexicon];
    if (ruleChange?.newValue !== undefined || lexChange?.newValue !== undefined) {
      this.activeSession?.triggerRecheck();
    }
  }

  private teardownActiveSession(): void {
    if (this.activeSession) {
      this.activeSession.destroy();
      this.activeSession = null;
      this.activeElement = null;
    }
  }
}
