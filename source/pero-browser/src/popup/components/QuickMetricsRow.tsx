import { IconBook2, IconScale } from '@tabler/icons-react';
import { StatCard } from '@shared/ui';
import styles from '../PopupApp.module.css';

interface QuickMetricsRowProps {
  readonly activeRulesCount: number;
  readonly totalRulesCount: number;
  readonly userWordsCount: number;
}

export function QuickMetricsRow({
  activeRulesCount,
  totalRulesCount,
  userWordsCount
}: QuickMetricsRowProps) {
  return (
    <div className={styles.metricsGrid}>
      <StatCard
        label="Правила"
        value={totalRulesCount > 0 ? `${activeRulesCount}/${totalRulesCount}` : '—'}
        icon={<IconScale size={15} />}
        size="sm"
      />
      <StatCard
        label="Словник"
        value={userWordsCount.toLocaleString('uk-UA')}
        icon={<IconBook2 size={15} />}
        size="sm"
      />
    </div>
  );
}
