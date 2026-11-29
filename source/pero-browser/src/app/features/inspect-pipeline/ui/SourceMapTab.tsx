import type { ReactNode } from 'react';
import type { OffsetAnchor } from '@shared/contracts/engine.contracts';
import { Badge, Text } from '@shared/ui';
import styles from './InspectorTabs.module.css';

interface SourceMapTabProps {
  readonly rawText: string;
  readonly normalizedText: string;
  readonly isIdentity: boolean;
  readonly anchors: ReadonlyArray<OffsetAnchor>;
}

const INVISIBLE_LABELS: Readonly<Record<number, string>> = {
  0x00a0: 'NBSP',
  0x00ad: 'SHY',
  0x200b: 'ZWSP',
  0x200e: 'LRM',
  0x200f: 'RLM',
  0x2028: 'LSEP',
  0x2029: 'PSEP',
  0x202f: 'NNBSP',
  0x2060: 'WJ',
  0xfeff: 'BOM'
};

function renderWithInvisibleMarkers(text: string): ReactNode[] {
  const nodes: ReactNode[] = [];
  let buffer = '';

  for (let i = 0; i < text.length; i++) {
    const code = text.charCodeAt(i);
    const label = INVISIBLE_LABELS[code];
    if (label || (code < 0x20 && code !== 0x09 && code !== 0x0a && code !== 0x0d)) {
      if (buffer.length > 0) {
        nodes.push(buffer);
        buffer = '';
      }
      nodes.push(
        <span key={`esc-${i}`} className={styles.escapeChip}>
          {label ?? `U+${code.toString(16).toUpperCase().padStart(4, '0')}`}
        </span>
      );
    } else {
      buffer += text[i] ?? '';
    }
  }
  if (buffer.length > 0) nodes.push(buffer);
  return nodes;
}

export function SourceMapTab({
  rawText,
  normalizedText,
  isIdentity,
  anchors
}: SourceMapTabProps) {
  return (
    <div className={styles.stack}>
      <div className={styles.row}>
        <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
          Проєкція координат SourceMap
        </Text>
        <Badge variant={isIdentity ? 'success' : 'warning'}>
          {isIdentity ? 'Identity (1:1 без зсувів)' : `Трансформовано (${anchors.length} якорів)`}
        </Badge>
      </div>

      <div>
        <Text variant="eyebrow">Сирий UTF-16 вхід ({rawText.length} симв.)</Text>
        <div className={styles.codeBox}>{renderWithInvisibleMarkers(rawText)}</div>
      </div>

      <div>
        <Text variant="eyebrow">Нормалізований текст NFC ({normalizedText.length} симв.)</Text>
        <div className={styles.codeBox}>{renderWithInvisibleMarkers(normalizedText)}</div>
      </div>

      {anchors.length > 0 && (
        <div className={styles.tableWrap}>
          <table className={styles.table}>
            <thead>
              <tr>
                <th>#</th>
                <th>Norm Start</th>
                <th>Norm Len</th>
                <th>Raw Start</th>
                <th>Raw Len</th>
                <th>Δ (Raw - Norm)</th>
              </tr>
            </thead>
            <tbody>
              {anchors.map((a, idx) => {
                const delta = a.rawStart + a.rawLength - (a.normalizedStart + a.normalizedLength);
                return (
                  <tr key={idx}>
                    <td>{idx}</td>
                    <td className={styles.numCell}>{a.normalizedStart}</td>
                    <td className={styles.numCell}>{a.normalizedLength}</td>
                    <td className={styles.numCell}>{a.rawStart}</td>
                    <td className={styles.numCell}>{a.rawLength}</td>
                    <td className={styles.numCell}>{delta >= 0 ? `+${delta}` : delta}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
