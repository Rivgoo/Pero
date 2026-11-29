import { useMemo } from 'react';
import {
  IconBook2,
  IconBooks,
  IconDatabase,
  IconMicroscope,
  IconScale,
  IconSettings,
  IconShieldCheck
} from '@tabler/icons-react';
import { IssuePresenter } from '@core/i18n/IssuePresenter';
import type { DiagnosticCategory } from '@shared/contracts/engine.contracts';
import { ActionCard, Heading, SectionCard, StatCard, Text } from '@shared/ui';
import { useCatalogStore } from '@app/entities/engine/model/catalogStore';
import { usePreferencesStore } from '@app/entities/preferences/model/preferencesStore';
import { QuickPlayground } from '@app/features/quick-check/ui/QuickPlayground';
import type { WorkbenchViewId } from '@app/widgets/WorkbenchShell/Sidebar';
import styles from './DashboardPage.module.css';

interface DashboardPageProps {
  readonly onNavigate: (view: WorkbenchViewId) => void;
}

export function DashboardPage({ onNavigate }: DashboardPageProps) {
  const catalog = useCatalogStore((s) => s.catalog);
  const ruleProfile = usePreferencesStore((s) => s.ruleProfile);
  const exclusions = usePreferencesStore((s) => s.exclusions);
  const userLexicon = usePreferencesStore((s) => s.userLexicon);

  const ukMeta = catalog?.languages[0];
  const allRules = ukMeta?.rules ?? [];

  const coverage = useMemo(() => {
    const disabledRules = new Set(ruleProfile.disabledRules);
    const disabledCats = new Set(ruleProfile.disabledCategories);
    const byCategory = new Map<DiagnosticCategory, { active: number; total: number }>();

    let activeTotal = 0;
    for (const rule of allRules) {
      const current = byCategory.get(rule.category) ?? { active: 0, total: 0 };
      current.total += 1;
      const isEnabled = !disabledRules.has(rule.id) && !disabledCats.has(rule.category);
      if (isEnabled) {
        current.active += 1;
        activeTotal += 1;
      }
      byCategory.set(rule.category, current);
    }

    return {
      activeTotal,
      total: allRules.length,
      categories: Array.from(byCategory.entries())
    };
  }, [allRules, ruleProfile.disabledRules, ruleProfile.disabledCategories]);

  const totalNgrams = (ukMeta?.bigramCount ?? 0) + (ukMeta?.trigramCount ?? 0);

  return (
    <div className={styles.page}>
      <section className={styles.kpiGrid}>
        <StatCard
          label="Словникова база FST"
          value={ukMeta ? ukMeta.entryCount.toLocaleString('uk-UA') : '—'}
          icon={<IconBooks size={18} />}
        >
          {ukMeta
            ? `${ukMeta.lemmaCount.toLocaleString('uk-UA')} лем · Формат v${ukMeta.formatVersion}`
            : 'Завантаження метаданих словника…'}
        </StatCard>

        <StatCard
          label="Модель N-грам"
          value={ukMeta ? totalNgrams.toLocaleString('uk-UA') : '—'}
          icon={<IconDatabase size={18} />}
          tone="secondary"
        >
          {ukMeta
            ? `${ukMeta.bigramCount.toLocaleString('uk-UA')} біграм · ${ukMeta.trigramCount.toLocaleString('uk-UA')} триграм`
            : 'Завантаження контекстної моделі…'}
        </StatCard>

        <StatCard
          label="Активні правила"
          value={coverage.total > 0 ? `${coverage.activeTotal}/${coverage.total}` : '—'}
          icon={<IconScale size={18} />}
          tone="accent"
        >
          Вимкнено: {coverage.total - coverage.activeTotal} · Перевизначень:{' '}
          {Object.keys(ruleProfile.severityOverrides).length}
        </StatCard>

        <StatCard
          label="Власний словник"
          value={userLexicon.words.length.toLocaleString('uk-UA')}
          icon={<IconBook2 size={18} />}
        >
          Вимкнених сайтів: {exclusions.disabledSites.length} · Полів: {exclusions.mutedFields.length}
        </StatCard>
      </section>

      <section className={styles.splitGrid}>
        <QuickPlayground onOpenInInspector={() => onNavigate('inspector')} />

        <SectionCard
          title="Покриття категорій"
          description="Співвідношення активних правил за лінгвістичними групами."
          icon={<IconShieldCheck size={18} />}
          iconTone="secondary"
        >
          {coverage.categories.map(([cat, stats]) => {
            const pct = stats.total > 0 ? (stats.active / stats.total) * 100 : 0;
            return (
              <div className={styles.categoryRow} key={cat}>
                <div className={styles.categoryLabelRow}>
                  <Text as="span" variant="micro" color="primary">
                    {IssuePresenter.getCategoryLabel(cat)}
                  </Text>
                  <Text as="span" variant="micro" tabularNums>
                    {stats.active}/{stats.total}
                  </Text>
                </div>
                <div className={styles.progressTrack}>
                  <div className={styles.progressFill} style={{ width: `${pct}%` }} />
                </div>
              </div>
            );
          })}
        </SectionCard>
      </section>

      <section className={styles.actionsGrid}>
        <ActionCard onClick={() => onNavigate('inspector')}>
          <div className={styles.actionInner}>
            <span className={styles.actionIcon} aria-hidden="true">
              <IconMicroscope size={20} />
            </span>
            <Heading as="h3" variant="h4">
              Інспектор рушія
            </Heading>
            <Text variant="body-sm">
              Досліджуйте SourceMap, токени, морфологію, арбітраж та Log-Linear скоринг орфографії.
            </Text>
          </div>
        </ActionCard>

        <ActionCard onClick={() => onNavigate('morphology')}>
          <div className={styles.actionInner}>
            <span className={styles.actionIcon} aria-hidden="true">
              <IconBooks size={20} />
            </span>
            <Heading as="h3" variant="h4">
              Морфологічний довідник
            </Heading>
            <Text variant="body-sm">
              Перевіряйте граматичні теги слів і переглядайте повні матриці відмінювання.
            </Text>
          </div>
        </ActionCard>

        <ActionCard onClick={() => onNavigate('settings')}>
          <div className={styles.actionInner}>
            <span className={styles.actionIcon} aria-hidden="true">
              <IconSettings size={20} />
            </span>
            <Heading as="h3" variant="h4">
              Налаштування та виключення
            </Heading>
            <Text variant="body-sm">
              Керуйте 41 правилом, рівнями важливості, власним словником та списком сайтів.
            </Text>
          </div>
        </ActionCard>
      </section>
    </div>
  );
}
