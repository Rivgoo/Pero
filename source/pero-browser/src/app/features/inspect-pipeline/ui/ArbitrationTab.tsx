import { IconScale } from '@tabler/icons-react';
import type { SuppressedDiagnosticDto } from '@shared/contracts/engine.contracts';
import { Badge, ClickToCopy, EmptyState, Text } from '@shared/ui';
import { CategoryBadge } from '@app/entities/diagnostic/ui/DiagnosticBadge';
import styles from './InspectorTabs.module.css';

interface ArbitrationTabProps {
  readonly suppressed: ReadonlyArray<SuppressedDiagnosticDto>;
}

export function ArbitrationTab({ suppressed }: ArbitrationTabProps) {
  if (suppressed.length === 0) {
    return (
      <EmptyState
        icon={<IconScale size={28} />}
        title="Немає приглушених діагностик"
        description="Усі виявлені діагностики не перетинались між собою під час sweep-line арбітражу."
      />
    );
  }

  return (
    <div className={styles.stack}>
      {suppressed.map((item, idx) => (
        <article className={styles.card} key={`${item.diagnostic.ruleId}-${idx}`}>
          <div className={styles.row}>
            <div className={styles.metaCluster}>
              <CategoryBadge category={item.diagnostic.category} />
              <ClickToCopy value={item.diagnostic.ruleId} mono />
            </div>
            <Badge variant="warning">Переможець: {item.winningRuleId}</Badge>
          </div>
          <Text variant="micro" tabularNums>
            Raw [{item.diagnostic.span.start}..{item.diagnostic.span.start + item.diagnostic.span.length}) ·
            Фрагмент: «{item.diagnostic.originalText}» · Впевненість: {item.diagnostic.confidence.toFixed(2)}
          </Text>
        </article>
      ))}
    </div>
  );
}
