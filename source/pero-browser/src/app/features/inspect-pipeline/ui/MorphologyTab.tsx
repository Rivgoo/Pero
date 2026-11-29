import { IconBook2 } from '@tabler/icons-react';
import { MorphologyPresenter } from '@core/i18n/MorphologyPresenter';
import type { ParagraphDto, TokenMorphologyDto } from '@shared/contracts/engine.contracts';
import { Badge, EmptyState } from '@shared/ui';
import styles from './InspectorTabs.module.css';

interface MorphologyTabProps {
  readonly paragraphs: ReadonlyArray<ParagraphDto>;
  readonly tokenMorphology: ReadonlyArray<TokenMorphologyDto>;
}

export function MorphologyTab({ paragraphs, tokenMorphology }: MorphologyTabProps) {
  if (tokenMorphology.length === 0) {
    return (
      <EmptyState
        icon={<IconBook2 size={28} />}
        title="Немає морфологічних даних"
        description="Введіть принаймні одне українське слово для аналізу граматичних тегів."
      />
    );
  }

  const tokenTextByIndex = new Map<number, string>();
  for (const p of paragraphs) {
    for (const s of p.sentences) {
      for (const t of s.tokens) {
        tokenTextByIndex.set(t.documentIndex, t.text);
      }
    }
  }

  return (
    <div className={styles.tableWrap}>
      <table className={styles.table}>
        <thead>
          <tr>
            <th>#</th>
            <th>Слово</th>
            <th>Обрана інтерпретація (Disambiguated)</th>
            <th>Кандидатів</th>
          </tr>
        </thead>
        <tbody>
          {tokenMorphology.map((tm) => {
            const word = tokenTextByIndex.get(tm.documentIndex) ?? `#${tm.documentIndex}`;
            const resolved = tm.resolved ? MorphologyPresenter.localizeEntry(tm.resolved) : null;

            return (
              <tr key={tm.documentIndex}>
                <td className={styles.mono}>#{tm.documentIndex}</td>
                <td style={{ fontWeight: 600 }}>{word}</td>
                <td>
                  {resolved ? (
                    <div className={styles.metaCluster}>
                      <Badge variant="accent">{resolved.lemma}</Badge>
                      <span>{resolved.localizedSummary}</span>
                    </div>
                  ) : (
                    <Badge variant="error">Невідомо у FST</Badge>
                  )}
                </td>
                <td className={styles.numCell}>{tm.candidates.length}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
