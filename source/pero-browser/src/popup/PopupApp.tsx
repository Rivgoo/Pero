import { useEffect, useState } from 'react';
import { IconShieldCheck, IconShieldOff } from '@tabler/icons-react';
import { EngineClient } from '@core/services/EngineClient';
import { storageRepository } from '@core/services/StorageRepository';
import {
  applyThemeToDocument,
  bindExtensionPageTheme,
  resolveThemeMode
} from '@core/services/ThemeService';
import type { EngineStatusResponse } from '@shared/contracts/engine.contracts';
import {
  MessageTypes,
  type MessageResponse,
  type TabGetPageStateMessage,
  type TabPageStateResponse,
  type TabRestoreMutedFieldsMessage
} from '@shared/contracts/messages.contracts';
import {
  DEFAULT_EXCLUSIONS,
  DEFAULT_PREFERENCES,
  DEFAULT_RULE_PROFILE,
  type PeroExclusions,
  type PeroPreferences,
  type PeroRuleProfile
} from '@shared/contracts/storage.contracts';
import { extractHostname, isSiteDisabled } from '@shared/lib/url/siteMatcher';
import { Switch } from '@shared/ui';
import { PopupHeader } from './components/PopupHeader';
import { QuickMetricsRow } from './components/QuickMetricsRow';
import { SiteControlCard } from './components/SiteControlCard';
import { WorkbenchLaunchers } from './components/WorkbenchLaunchers';
import styles from './PopupApp.module.css';

export function PopupApp() {
  const [preferences, setPreferences] = useState<PeroPreferences>(DEFAULT_PREFERENCES);
  const [ruleProfile, setRuleProfile] = useState<PeroRuleProfile>(DEFAULT_RULE_PROFILE);
  const [exclusions, setExclusions] = useState<PeroExclusions>(DEFAULT_EXCLUSIONS);
  const [userWordsCount, setUserWordsCount] = useState(0);
  const [totalRulesCount, setTotalRulesCount] = useState(41);
  const [allRuleEntries, setAllRuleEntries] = useState<
    ReadonlyArray<{ readonly id: string; readonly category: string }>
  >([]);

  const [engineStatus, setEngineStatus] = useState<EngineStatusResponse>({
    state: 'sleeping',
    hasOffscreenDocument: false
  });
  const [activeTabId, setActiveTabId] = useState<number | null>(null);
  const [activeHostname, setActiveHostname] = useState<string | null>(null);
  const [pageState, setPageState] = useState<TabPageStateResponse | null>(null);

  const manifestVersion = chrome.runtime.getManifest().version;

  useEffect(() => {
    const unbindTheme = bindExtensionPageTheme();
    let cancelled = false;

    async function hydrate() {
      const [snapshot, status, tabs] = await Promise.all([
        storageRepository.readSnapshot(),
        EngineClient.getEngineStatus(),
        chrome.tabs.query({ active: true, currentWindow: true }).catch(() => [])
      ]);

      if (cancelled) return;

      setPreferences(snapshot.preferences);
      setRuleProfile(snapshot.ruleProfile);
      setExclusions(snapshot.exclusions);
      setUserWordsCount(snapshot.userLexicon.words.length);
      setEngineStatus(status);

      const cachedRules = snapshot.catalogCache?.catalog.languages[0]?.rules;
      if (cachedRules && cachedRules.length > 0) {
        setTotalRulesCount(cachedRules.length);
        setAllRuleEntries(cachedRules.map((r) => ({ id: r.id, category: r.category })));
      }

      const activeTab = tabs[0];
      const host = extractHostname(activeTab?.url);
      setActiveHostname(host);
      setActiveTabId(activeTab?.id ?? null);

      if (activeTab?.id !== undefined && host) {
        try {
          const msg: TabGetPageStateMessage = {
            target: 'content',
            type: MessageTypes.TabGetPageState
          };
          const res = (await chrome.tabs.sendMessage(activeTab.id, msg)) as
            | MessageResponse<TabPageStateResponse>
            | undefined;
          if (!cancelled && res?.success && res.data) {
            setPageState(res.data);
          }
        } catch {
          // Content script may not be injected on freshly opened restricted tabs
        }
      }
    }

    void hydrate();

    return () => {
      cancelled = true;
      unbindTheme();
    };
  }, []);

  const resolvedTheme = resolveThemeMode(preferences.theme);
  const isSiteEnabled = activeHostname
    ? !isSiteDisabled(activeHostname, exclusions.disabledSites)
    : false;

  const activeRulesCount = (() => {
    if (allRuleEntries.length === 0) {
      return Math.max(0, totalRulesCount - ruleProfile.disabledRules.length);
    }
    const disabledRuleSet = new Set(ruleProfile.disabledRules);
    const disabledCatSet = new Set<string>(ruleProfile.disabledCategories);
    return allRuleEntries.filter(
      (r) => !disabledRuleSet.has(r.id) && !disabledCatSet.has(r.category)
    ).length;
  })();

  const handleGlobalToggle = async (checked: boolean) => {
    const next = await storageRepository.updatePreferences({ globalEnabled: checked });
    setPreferences(next);
  };

  const handleSiteToggle = async (enable: boolean) => {
    if (!activeHostname) return;
    const next = await storageRepository.toggleSiteDisabled(activeHostname, !enable, 'host');
    setExclusions(next);
  };

  const handleToggleTheme = async () => {
    const nextTheme = resolvedTheme === 'dark' ? 'light' : 'dark';
    applyThemeToDocument(nextTheme);
    const next = await storageRepository.updatePreferences({ theme: nextTheme });
    setPreferences(next);
  };

  const handleRestoreMutedFields = async () => {
    if (activeHostname) {
      const next = await storageRepository.clearMutedFieldsForHost(activeHostname);
      setExclusions(next);
    }
    if (activeTabId !== null) {
      try {
        const msg: TabRestoreMutedFieldsMessage = {
          target: 'content',
          type: MessageTypes.TabRestoreMutedFields
        };
        await chrome.tabs.sendMessage(activeTabId, msg);
      } catch {
        // Ignore if tab navigated away
      }
    }
    setPageState((prev) =>
      prev
        ? { ...prev, sessionMutedFieldCount: 0, persistedMutedFieldCount: 0 }
        : null
    );
  };

  return (
    <main className={styles.popupRoot}>
      <PopupHeader
        version={manifestVersion}
        engineStatus={engineStatus}
        resolvedTheme={resolvedTheme}
        onToggleTheme={() => {
          void handleToggleTheme();
        }}
      />

      <section className={styles.section}>
        <span className={styles.eyebrow}>Перевірка тексту</span>
        <div className={styles.controlCard}>
          <div className={styles.controlRow}>
            <div className={styles.controlMeta}>
              {preferences.globalEnabled ? (
                <IconShieldCheck size={18} color="var(--color-success-text)" aria-hidden="true" />
              ) : (
                <IconShieldOff size={18} color="var(--color-text-tertiary)" aria-hidden="true" />
              )}
              <div className={styles.controlText}>
                <span className={styles.controlName}>Перевіряти тексти</span>
                <span className={styles.controlSub}>
                  {preferences.globalEnabled ? 'Активно у браузері' : 'Глобально вимкнено'}
                </span>
              </div>
            </div>
            <Switch
              checked={preferences.globalEnabled}
              onCheckedChange={(checked) => {
                void handleGlobalToggle(checked);
              }}
              aria-label="Глобальне ввімкнення Pero"
            />
          </div>
        </div>
      </section>

      <section className={styles.section}>
        <span className={styles.eyebrow}>Поточний сайт</span>
        <SiteControlCard
          hostname={activeHostname}
          globalEnabled={preferences.globalEnabled}
          isSiteEnabled={isSiteEnabled}
          pageState={pageState}
          onToggleSite={(enable) => {
            void handleSiteToggle(enable);
          }}
          onRestoreMutedFields={() => {
            void handleRestoreMutedFields();
          }}
        />
      </section>

      <QuickMetricsRow
        activeRulesCount={activeRulesCount}
        totalRulesCount={totalRulesCount}
        userWordsCount={userWordsCount}
      />

      <WorkbenchLaunchers />
    </main>
  );
}
