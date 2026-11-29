import { IconCheck } from '@tabler/icons-react';
import { IssuePresenter } from '@core/i18n/IssuePresenter';
import type { Diagnostic, PresentedFix } from '@shared/contracts/engine.contracts';
import { Button, ClickToCopy, EmptyState, Text } from '@shared/ui';
import { CategoryBadge, SeverityBadge } from '@app/entities/diagnostic/ui/DiagnosticBadge';
import styles from './InspectorTabs.module.css';

interface DiagnosticsTabProps {
  readonly diagnostics: ReadonlyArray<Diagnostic>;
  readonly selectedIndex: number | null;
  readonly onSelect: (idx: number) => void;
  readonly onApplyFix: (fix: PresentedFix) => void;
}

export function DiagnosticsTab({
  diagnostics,
  selectedIndex,
  onSelect,
  onApplyFix
}: DiagnosticsTabProps) {
  if (diagnostics.length === 0) {
    return (
      <EmptyState
        icon={<IconCheck size={28} />}
        title="Зауважень не виявлено"
        description="Текст пройшов усі активні етапи перевірки без діагностик."
      />
    );
  }

  return (
    <div className={styles.stack}>
      {diagnostics.map((raw, idx) => {
        const diag = IssuePresenter.hydrate(raw);
        return (
          <article
            key={`${diag.ruleId}-${diag.span.start}-${idx}`}
            className={styles.card}
            data-selected={selectedIndex === idx || undefined}
            onClick={() => onSelect(idx)}
          >
            <div className={styles.row}>
              <div className={styles.metaCluster}>
                <CategoryBadge category={diag.category} />
                <SeverityBadge severity={diag.severity} />
                <ClickToCopy value={diag.ruleId} mono />
              </div>
              <span className={styles.mono}>
                Raw [{diag.span.start}..{diag.span.start + diag.span.length}) · conf{' '}
                {diag.confidence.toFixed(2)}
                {diag.sourceAnalyzer ? ` · ${diag.sourceAnalyzer}` : ''}
              </span>
            </div>

            <div>
              <Text as="div" variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                {diag.title} — «{diag.originalText}»
              </Text>
              <Text as="div" variant="micro">
                {diag.description}
              </Text>
            </div>

            {diag.hydratedFixes.length > 0 && (
              <div className={styles.metaCluster}>
                {diag.hydratedFixes.map((fix, fIdx) => (
                  <Button
                    key={fIdx}
                    size="sm"
                    variant={
                      fix.tone === 'destructive'
                        ? 'destructive'
                        : fIdx === 0
                          ? 'primary'
                          : 'outline'
                    }
                    onClick={(e) => {
                      e.stopPropagation();
                      onApplyFix(fix);
                    }}
                  >
                    {fix.label}
                    {fix.secondaryHint ? ` (${fix.secondaryHint})` : ''}
                  </Button>
                ))}
              </div>
            )}
          </article>
        );
      })}
    </div>
  );
}
