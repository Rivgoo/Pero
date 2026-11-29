import { IconSparkles } from '@tabler/icons-react';
import type { SpellCheckTrace } from '@shared/contracts/engine.contracts';
import { Badge, EmptyState, Text } from '@shared/ui';
import styles from './InspectorTabs.module.css';

interface SpellEnergyTabProps {
  readonly traces: ReadonlyArray<SpellCheckTrace>;
}

export function SpellEnergyTab({ traces }: SpellEnergyTabProps) {
  if (traces.length === 0) {
    return (
      <EmptyState
        icon={<IconSparkles size={28} />}
        title="Трасування орфографії порожнє"
        description="У тексті немає невідомих слів, які потребували б ранжування кандидатів."
      />
    );
  }

  return (
    <div className={styles.stack}>
      {traces.map((trace, idx) => (
        <article className={styles.card} key={`${trace.word}-${idx}`}>
          <div className={styles.row}>
            <Text variant="body-sm" color="primary" style={{ fontWeight: 700 }}>
              «{trace.word}»{' '}
              <span className={styles.mono}>
                [{trace.span.start}..{trace.span.start + trace.span.length})
              </span>
            </Text>
            <div className={styles.metaCluster}>
              {trace.skippedAsClaimed && <Badge variant="warning">Захоплено PreSpelling</Badge>}
              {trace.skippedAsNonNative && <Badge variant="default">Некириличне слово</Badge>}
              {!trace.skippedAsClaimed && !trace.skippedAsNonNative && (
                <Badge variant="secondary">Кандидатів: {trace.candidates.length}</Badge>
              )}
            </div>
          </div>

          {trace.candidates.length > 0 && (
            <div className={styles.tableWrap}>
              <table className={styles.table}>
                <thead>
                  <tr>
                    <th>Кандидат</th>
                    <th className={styles.numCell}>Total E ↓</th>
                    <th className={styles.numCell}>Edit</th>
                    <th className={styles.numCell}>Unigram</th>
                    <th className={styles.numCell}>Bigram</th>
                    <th className={styles.numCell}>Trigram</th>
                    <th className={styles.numCell}>Morph</th>
                    <th className={styles.numCell}>Session</th>
                    <th className={styles.numCell}>Heur</th>
                  </tr>
                </thead>
                <tbody>
                  {trace.candidates.map((cand, cIdx) => (
                    <tr key={cand.word}>
                      <td style={{ fontWeight: cIdx === 0 ? 700 : 500 }}>
                        {cIdx === 0 ? `★ ${cand.word}` : cand.word}
                      </td>
                      <td className={styles.numCell}>{cand.totalEnergy.toFixed(3)}</td>
                      <td className={styles.numCell}>{cand.editCost.toFixed(2)}</td>
                      <td className={styles.numCell}>{cand.unigramPrior.toFixed(2)}</td>
                      <td className={styles.numCell}>{cand.bigramContext.toFixed(2)}</td>
                      <td className={styles.numCell}>{cand.trigramContext.toFixed(2)}</td>
                      <td className={styles.numCell}>{cand.morphologicalAgreement.toFixed(2)}</td>
                      <td className={styles.numCell}>{cand.sessionBonus.toFixed(2)}</td>
                      <td className={styles.numCell}>{cand.heuristicConfidence.toFixed(2)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </article>
      ))}
    </div>
  );
}
