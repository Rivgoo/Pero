import { useDeferredValue, useMemo, useState } from 'react';
import { IconRotateClockwise, IconScale } from '@tabler/icons-react';
import { IssuePresenter } from '@core/i18n/IssuePresenter';
import type {
  DiagnosticCategory,
  DiagnosticSeverity,
  RuleDescriptor
} from '@shared/contracts/engine.contracts';
import {
  Badge,
  Button,
  ClickToCopy,
  ConfirmDialog,
  EmptyState,
  FilterPillsBar,
  SearchInput,
  Select,
  Switch,
  Text,
  useToastStore
} from '@shared/ui';
import { useCatalogStore } from '@app/entities/engine/model/catalogStore';
import { usePreferencesStore } from '@app/entities/preferences/model/preferencesStore';
import { RULE_PRESETS } from '../model/rulePresets';
import styles from './RulesManager.module.css';

type CategoryFilter = 'ALL' | DiagnosticCategory;
type SeverityOptionValue = 'Default' | DiagnosticSeverity;

const SEVERITY_OPTIONS = [
  { value: 'Default' as const, label: 'Стандартно' },
  { value: 'Error' as const, label: 'Помилка' },
  { value: 'Warning' as const, label: 'Попередження' },
  { value: 'Info' as const, label: 'Рекомендація' }
];

export function RulesManager() {
  const catalog = useCatalogStore((s) => s.catalog);
  const ruleProfile = usePreferencesStore((s) => s.ruleProfile);
  const toggleRule = usePreferencesStore((s) => s.toggleRule);
  const toggleCategory = usePreferencesStore((s) => s.toggleCategory);
  const setRuleSeverity = usePreferencesStore((s) => s.setRuleSeverity);
  const updateRuleProfile = usePreferencesStore((s) => s.updateRuleProfile);
  const resetRuleProfile = usePreferencesStore((s) => s.resetRuleProfile);
  const addToast = useToastStore((s) => s.addToast);

  const [query, setQuery] = useState('');
  const [selectedCategory, setSelectedCategory] = useState<CategoryFilter>('ALL');
  const [confirmResetOpen, setConfirmResetOpen] = useState(false);

  const deferredQuery = useDeferredValue(query.trim().toLowerCase());
  const allRules: ReadonlyArray<RuleDescriptor> = catalog?.languages[0]?.rules ?? [];

  const disabledRuleSet = useMemo(
    () => new Set(ruleProfile.disabledRules),
    [ruleProfile.disabledRules]
  );
  const disabledCategorySet = useMemo(
    () => new Set(ruleProfile.disabledCategories),
    [ruleProfile.disabledCategories]
  );

  const categoryCounts = useMemo(() => {
    const map = new Map<DiagnosticCategory, number>();
    for (const rule of allRules) {
      map.set(rule.category, (map.get(rule.category) ?? 0) + 1);
    }
    return map;
  }, [allRules]);

  const filterItems = useMemo(() => {
    const items: Array<{ id: CategoryFilter; label: string; count: number }> = [
      { id: 'ALL', label: 'Усі', count: allRules.length }
    ];
    for (const [cat, count] of categoryCounts.entries()) {
      items.push({ id: cat, label: IssuePresenter.getCategoryLabel(cat), count });
    }
    return items;
  }, [allRules.length, categoryCounts]);

  const groupedFiltered = useMemo(() => {
    const groups = new Map<DiagnosticCategory, RuleDescriptor[]>();
    for (const rule of allRules) {
      if (selectedCategory !== 'ALL' && rule.category !== selectedCategory) {
        continue;
      }
      if (deferredQuery.length > 0) {
        const meta = IssuePresenter.getRuleMetadata(rule.id);
        const hay = `${rule.id} ${meta?.title ?? ''} ${meta?.description ?? ''}`.toLowerCase();
        if (!hay.includes(deferredQuery)) {
          continue;
        }
      }
      const list = groups.get(rule.category) ?? [];
      list.push(rule);
      groups.set(rule.category, list);
    }
    return Array.from(groups.entries());
  }, [allRules, selectedCategory, deferredQuery]);

  const handleApplyPreset = async (presetId: string) => {
    const preset = RULE_PRESETS.find((p) => p.id === presetId);
    if (!preset) return;
    await updateRuleProfile({
      disabledCategories: [...preset.disabledCategories],
      disabledRules: [...preset.disabledRules]
    });
    addToast({ variant: 'success', message: `Застосовано профіль «${preset.label}».` });
  };

  return (
    <div className={styles.stack}>
      <div className={styles.toolbar}>
        <div className={styles.presetsRow}>
          {RULE_PRESETS.map((preset) => (
            <Button
              key={preset.id}
              variant="outline"
              size="sm"
              onClick={() => {
                void handleApplyPreset(preset.id);
              }}
            >
              {preset.label}
            </Button>
          ))}
        </div>

        <Button
          variant="ghost"
          size="sm"
          leftSlot={<IconRotateClockwise size={15} />}
          onClick={() => setConfirmResetOpen(true)}
        >
          Скинути правила
        </Button>
      </div>

      <SearchInput
        value={query}
        onChangeValue={setQuery}
        placeholder="Пошук правила за назвою, описом або кодом…"
      />

      <FilterPillsBar
        items={filterItems}
        activeId={selectedCategory}
        onChange={setSelectedCategory}
        ariaLabel="Фільтр категорій правил"
      />

      {groupedFiltered.length === 0 ? (
        <EmptyState
          icon={<IconScale size={28} />}
          title="Правил не знайдено"
          description="Змініть пошуковий запит або оберіть іншу категорію."
        />
      ) : (
        groupedFiltered.map(([category, rules]) => {
          const isCategoryEnabled = !disabledCategorySet.has(category);
          return (
            <div className={styles.categoryGroup} key={category}>
              <div className={styles.categoryHeader}>
                <div style={{ display: 'flex', alignItems: 'center', gap: 'var(--space-2)' }}>
                  <Text as="span" variant="body-sm" color="primary" style={{ fontWeight: 700 }}>
                    {IssuePresenter.getCategoryLabel(category)}
                  </Text>
                  <Badge variant="default">{rules.length}</Badge>
                </div>
                <Switch
                  size="sm"
                  checked={isCategoryEnabled}
                  onCheckedChange={(checked) => {
                    void toggleCategory(category, checked);
                  }}
                  aria-label={`Категорія ${IssuePresenter.getCategoryLabel(category)}`}
                />
              </div>

              {rules.map((rule) => {
                const locale = IssuePresenter.getRuleMetadata(rule.id);
                const isRuleEnabled = !disabledRuleSet.has(rule.id);
                const overrideValue: SeverityOptionValue =
                  ruleProfile.severityOverrides[rule.id] ?? 'Default';

                return (
                  <div
                    className={styles.ruleCard}
                    key={rule.id}
                    data-dimmed={(!isCategoryEnabled || !isRuleEnabled) || undefined}
                  >
                    <div className={styles.ruleInfo}>
                      <Text as="div" variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                        {locale?.title ?? rule.id}
                      </Text>
                      <Text as="div" variant="micro">
                        {locale?.description ?? rule.id}
                      </Text>
                      <div className={styles.ruleMeta}>
                        <ClickToCopy value={rule.id} mono />
                        <Badge variant="default">P{rule.arbitrationPriority}</Badge>
                        <Badge variant="default">
                          {IssuePresenter.getSeverityLabel(rule.defaultSeverity)}
                        </Badge>
                      </div>
                    </div>

                    <div className={styles.ruleControls}>
                      <div className={styles.severitySelect}>
                        <Select<SeverityOptionValue>
                          size="sm"
                          value={overrideValue}
                          disabled={!isCategoryEnabled || !isRuleEnabled}
                          ariaLabel={`Рівень важливості для ${rule.id}`}
                          options={SEVERITY_OPTIONS}
                          onChange={(val) => {
                            void setRuleSeverity(rule.id, val);
                          }}
                        />
                      </div>

                      <Switch
                        checked={isRuleEnabled}
                        disabled={!isCategoryEnabled}
                        onCheckedChange={(checked) => {
                          void toggleRule(rule.id, checked);
                        }}
                        aria-label={locale?.title ?? rule.id}
                      />
                    </div>
                  </div>
                );
              })}
            </div>
          );
        })
      )}

      <ConfirmDialog
        open={confirmResetOpen}
        onOpenChange={setConfirmResetOpen}
        tone="warning"
        title="Скинути налаштування правил?"
        description="Усі вимкнені правила, категорії та перевизначення рівнів важливості повернуться до стандартних."
        confirmLabel="Скинути"
        onConfirm={async () => {
          await resetRuleProfile();
          addToast({ variant: 'success', message: 'Профіль правил відновлено.' });
        }}
      />
    </div>
  );
}
