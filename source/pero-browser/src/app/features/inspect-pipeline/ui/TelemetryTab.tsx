import { IconActivity } from '@tabler/icons-react';
import type { EngineWarning, TelemetrySnapshot } from '@shared/contracts/engine.contracts';
import { Badge, EmptyState, Text } from '@shared/ui';
import styles from './InspectorTabs.module.css';

interface TelemetryTabProps {
  readonly telemetry?: TelemetrySnapshot;
  readonly warnings?: ReadonlyArray<EngineWarning>;
  readonly processingTimeMs?: number;
}

export function TelemetryTab({ telemetry, warnings, processingTimeMs }: TelemetryTabProps) {
  const entries = telemetry ? Object.entries(telemetry.timingsMs) : [];
  const maxMs = entries.reduce((acc, [, v]) => Math.max(acc, v), 0.01);

  return (
    <div className={styles.stack}>
      {processingTimeMs !== undefined && (
        <div className={styles.row}>
          <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
            Загальний час відповіді WASM-хоста
          </Text>
          <Badge variant="accent">{processingTimeMs.toFixed(2)} ms</Badge>
        </div>
      )}

      {entries.length === 0 ? (
        <EmptyState
          icon={<IconActivity size={28} />}
          title="Немає метрик телеметрії"
          description="Запустіть інспекцію тексту для збору часових профілів конвеєра."
        />
      ) : (
        <div className={styles.tableWrap}>
          <table className={styles.table}>
            <thead>
              <tr>
                <th>Етап / Аналізатор</th>
                <th className={styles.numCell}>Час (ms)</th>
                <th>Профіль</th>
              </tr>
            </thead>
            <tbody>
              {entries.map(([stage, ms]) => (
                <tr key={stage}>
                  <td className={styles.mono}>{stage}</td>
                  <td className={styles.numCell}>{ms.toFixed(3)}</td>
                  <td>
                    <div className={styles.barTrack}>
                      <div
                        className={styles.barFill}
                        style={{ width: `${Math.max(4, Math.min(100, (ms / maxMs) * 100))}%` }}
                      />
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {warnings && warnings.length > 0 && (
        <div className={styles.stack}>
          <Text variant="eyebrow">Попередження рушія ({warnings.length})</Text>
          {warnings.map((w, idx) => (
            <div className={styles.card} key={`${w.code}-${idx}`}>
              <div className={styles.metaCluster}>
                <Badge variant="warning">{w.code}</Badge>
                {w.component && <Badge variant="default">{w.component}</Badge>}
              </div>
              <Text variant="micro">{w.message}</Text>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
