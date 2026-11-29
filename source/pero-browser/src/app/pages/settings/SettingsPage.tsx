import {
  IconBook2,
  IconBug,
  IconCpu,
  IconPalette,
  IconRefresh,
  IconScale,
  IconWorldOff
} from '@tabler/icons-react';
import type {
  PopoverThemeMode,
  PopoverTriggerMode,
  UnderlineColorMode
} from '@shared/contracts/storage.contracts';
import {
  Badge,
  Button,
  SectionCard,
  SegmentedControl,
  Select,
  SettingsLayout,
  SliderField,
  Switch,
  Text,
  useToastStore,
  type SettingsNavItem
} from '@shared/ui';
import { useCatalogStore } from '@app/entities/engine/model/catalogStore';
import { EngineStatusBadge } from '@app/entities/engine/ui/EngineStatusBadge';
import { usePreferencesStore } from '@app/entities/preferences/model/preferencesStore';
import { ExclusionsManager } from '@app/features/manage-exclusions/ui/ExclusionsManager';
import { UserLexiconManager } from '@app/features/manage-lexicon/ui/UserLexiconManager';
import { RulesManager } from '@app/features/manage-rules/ui/RulesManager';
import { ThemeToggle } from '@app/features/theme-switcher/ui/ThemeToggle';
import styles from './SettingsPage.module.css';

export type SettingsTabId = 'general' | 'rules' | 'dictionary' | 'exclusions' | 'engine';

interface SettingsPageProps {
  readonly activeTab: SettingsTabId;
  readonly onTabChange: (tab: SettingsTabId) => void;
}

export function SettingsPage({ activeTab, onTabChange }: SettingsPageProps) {
  const preferences = usePreferencesStore((s) => s.preferences);
  const ruleProfile = usePreferencesStore((s) => s.ruleProfile);
  const exclusions = usePreferencesStore((s) => s.exclusions);
  const userLexicon = usePreferencesStore((s) => s.userLexicon);
  const updatePreferences = usePreferencesStore((s) => s.updatePreferences);
  const updateRuleProfile = usePreferencesStore((s) => s.updateRuleProfile);

  const catalog = useCatalogStore((s) => s.catalog);
  const engineStatus = useCatalogStore((s) => s.status);
  const isCatalogLoading = useCatalogStore((s) => s.isLoading);
  const restartWorker = useCatalogStore((s) => s.restartWorker);
  const addToast = useToastStore((s) => s.addToast);

  const totalRules = catalog?.languages[0]?.rules.length ?? 41;

  const navItems: ReadonlyArray<SettingsNavItem<SettingsTabId>> = [
    { id: 'general', label: 'Загальні й вигляд', icon: <IconPalette size={17} /> },
    {
      id: 'rules',
      label: 'Правила перевірки',
      icon: <IconScale size={17} />,
      badge: <Badge variant="default">{totalRules}</Badge>
    },
    {
      id: 'dictionary',
      label: 'Власний словник',
      icon: <IconBook2 size={17} />,
      badge: <Badge variant="default">{userLexicon.words.length}</Badge>
    },
    {
      id: 'exclusions',
      label: 'Сайти та поля',
      icon: <IconWorldOff size={17} />,
      badge: (
        <Badge variant="default">
          {exclusions.disabledSites.length + exclusions.mutedFields.length}
        </Badge>
      )
    },
    { id: 'engine', label: 'Рушій і діагностика', icon: <IconCpu size={17} /> }
  ];

  return (
    <div className={styles.page}>
      <SettingsLayout.Root activeTab={activeTab} onTabChange={onTabChange}>
        <SettingsLayout.Sidebar items={navItems} />

        <SettingsLayout.Content>
          {activeTab === 'general' && (
            <>
              <SectionCard
                title="Оформлення інтерфейсу"
                description="Налаштуйте світлу (Archival Paper) або темну (Graphite Ink) тему панелі та підказок."
                icon={<IconPalette size={18} />}
              >
                <div className={styles.row}>
                  <div className={styles.rowText}>
                    <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                      Тема панелі інструментів і Popup
                    </Text>
                    <Text variant="micro">Миттєво синхронізується між усіма вікнами Pero</Text>
                  </div>
                  <div className={styles.controlBox}>
                    <ThemeToggle variant="segmented" />
                  </div>
                </div>

                <div className={styles.row}>
                  <div className={styles.rowText}>
                    <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                      Тема спливаючої підказки на сайтах
                    </Text>
                    <Text variant="micro">
                      За замовчуванням відповідає обраній темі Pero
                    </Text>
                  </div>
                  <div className={styles.controlBox}>
                    <Select<PopoverThemeMode>
                      size="sm"
                      ariaLabel="Тема спливаючої підказки"
                      value={preferences.popoverTheme}
                      onChange={(val) => {
                        void updatePreferences({ popoverTheme: val });
                      }}
                      options={[
                        { value: 'match-pero', label: 'Як у темі Pero' },
                        { value: 'auto-page', label: 'Адаптивна під сайт' },
                        { value: 'light', label: 'Завжди світла' },
                        { value: 'dark', label: 'Завжди темна' }
                      ]}
                    />
                  </div>
                </div>
              </SectionCard>

              <SectionCard
                title="Поведінка підсвітки та підказок"
                description="Керуйте способом відкриття карток виправлень і кольоровим кодуванням підкреслень."
                icon={<IconScale size={18} />}
                iconTone="secondary"
              >
                <div className={styles.row}>
                  <div className={styles.rowText}>
                    <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                      Спосіб відкриття підказки
                    </Text>
                    <Text variant="micro">Наведення на підкреслення (220 ms) або лише клік</Text>
                  </div>
                  <div className={styles.controlBox}>
                    <SegmentedControl<PopoverTriggerMode>
                      size="sm"
                      ariaLabel="Спосіб відкриття підказки"
                      value={preferences.popoverTrigger}
                      onChange={(val) => {
                        void updatePreferences({ popoverTrigger: val });
                      }}
                      options={[
                        { value: 'hover-and-click', label: 'Наведення й клік' },
                        { value: 'click-only', label: 'Лише клік' }
                      ]}
                    />
                  </div>
                </div>

                <div className={styles.row}>
                  <div className={styles.rowText}>
                    <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                      Кольорове кодування підкреслень
                    </Text>
                    <Text variant="micro">
                      4 канали категорій (рекомендовано) або 3 рівні важливості
                    </Text>
                  </div>
                  <div className={styles.controlBox}>
                    <SegmentedControl<UnderlineColorMode>
                      size="sm"
                      ariaLabel="Режим кольору підкреслень"
                      value={preferences.underlineColorMode}
                      onChange={(val) => {
                        void updatePreferences({ underlineColorMode: val });
                      }}
                      options={[
                        { value: 'category', label: 'За категорією' },
                        { value: 'severity', label: 'За рівнем' }
                      ]}
                    />
                  </div>
                </div>

                <div className={styles.row}>
                  <div className={styles.rowText}>
                    <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                      Кутовий індикатор у полі введення
                    </Text>
                    <Text variant="micro">
                      Компактний значок стану й швидкого переходу між зауваженнями
                    </Text>
                  </div>
                  <Switch
                    checked={preferences.showFieldStatusPill}
                    onCheckedChange={(checked) => {
                      void updatePreferences({ showFieldStatusPill: checked });
                    }}
                    aria-label="Кутовий індикатор у полі введення"
                  />
                </div>

                <div className={styles.row}>
                  <div className={styles.rowText}>
                    <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                      Приховувати системне підкреслення браузера
                    </Text>
                    <Text variant="micro">
                      Запобігає накладанню стандартної червоної лінії Chrome поверх Pero
                    </Text>
                  </div>
                  <Switch
                    checked={preferences.suppressNativeSpellcheck}
                    onCheckedChange={(checked) => {
                      void updatePreferences({ suppressNativeSpellcheck: checked });
                    }}
                    aria-label="Приховувати системне підкреслення браузера"
                  />
                </div>
              </SectionCard>
            </>
          )}

          {activeTab === 'rules' && <RulesManager />}

          {activeTab === 'dictionary' && (
            <SectionCard
              title="Власний словник винятків"
              description="Слова з цього списку автоматично вважаються правильними у всіх текстових полях."
              icon={<IconBook2 size={18} />}
              badge={<Badge variant="accent">{userLexicon.words.length}</Badge>}
            >
              <UserLexiconManager />
            </SectionCard>
          )}

          {activeTab === 'exclusions' && <ExclusionsManager />}

          {activeTab === 'engine' && (
            <>
              <SectionCard
                title="Параметри аналізу рушія"
                description="Тонке налаштування алгоритмів підбору варіантів Pero Engine."
                icon={<IconCpu size={18} />}
                iconTone="secondary"
              >
                <SliderField
                  label="Максимум варіантів на помилку"
                  description="Обмежує кількість кнопок виправлення у спливаючій картці (1–10)."
                  min={1}
                  max={10}
                  step={1}
                  value={ruleProfile.maxSuggestionsPerDiagnostic}
                  onChange={(val) => {
                    void updateRuleProfile({ maxSuggestionsPerDiagnostic: val });
                  }}
                />

                <div className={styles.row}>
                  <div className={styles.rowText}>
                    <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                      Глибокий нечіткий пошук (Deep Fuzzy FST)
                    </Text>
                    <Text variant="micro">
                      Знаходить складні багатолітерні помилки ціною трохи більшого часу перевірки
                    </Text>
                  </div>
                  <Switch
                    checked={ruleProfile.enableDeepFuzzy}
                    onCheckedChange={(checked) => {
                      void updateRuleProfile({ enableDeepFuzzy: checked });
                    }}
                    aria-label="Глибокий нечіткий пошук"
                  />
                </div>
              </SectionCard>

              <SectionCard
                title="Стан WASM-воркера та діагностика"
                description="Керування фоновим .NET 11 WASM-процесом та журналюванням розробника."
                icon={<IconBug size={18} />}
                iconTone="warning"
                badge={
                  <EngineStatusBadge
                    status={engineStatus}
                    engineVersion={catalog?.engineVersion}
                  />
                }
              >
                <div className={styles.row}>
                  <div className={styles.rowText}>
                    <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                      Режим журналювання розробника
                    </Text>
                    <Text variant="micro">
                      Виводить JSON-запити, відповіді та телеметрію у консоль Offscreen-документа
                    </Text>
                  </div>
                  <Switch
                    checked={preferences.debugMode}
                    onCheckedChange={(checked) => {
                      void updatePreferences({ debugMode: checked });
                    }}
                    aria-label="Режим журналювання розробника"
                  />
                </div>

                <div className={styles.row}>
                  <div className={styles.rowText}>
                    <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                      Перезапустити фоновий рушій WASM
                    </Text>
                    <Text variant="micro">
                      Очищає кеші FST та повторно ініціалізує Offscreen-документ
                    </Text>
                  </div>
                  <Button
                    variant="outline"
                    size="sm"
                    isLoading={isCatalogLoading}
                    leftSlot={<IconRefresh size={15} />}
                    onClick={() => {
                      void restartWorker().then((ok) => {
                        addToast({
                          variant: ok ? 'success' : 'error',
                          message: ok
                            ? 'Фоновий рушій WASM перезапущено.'
                            : 'Не вдалося перезапустити рушій.'
                        });
                      });
                    }}
                  >
                    Перезапустити
                  </Button>
                </div>
              </SectionCard>
            </>
          )}
        </SettingsLayout.Content>
      </SettingsLayout.Root>
    </div>
  );
}
