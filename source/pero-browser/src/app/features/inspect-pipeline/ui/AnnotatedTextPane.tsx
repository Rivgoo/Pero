import type { ReactNode } from 'react';
import { resolveDiagnosticChannel } from '@shared/config/diagnosticChannels';
import type { Diagnostic } from '@shared/contracts/engine.contracts';
import styles from './AnnotatedTextPane.module.css';

interface AnnotatedTextPaneProps {
  readonly rawText: string;
  readonly diagnostics: ReadonlyArray<Diagnostic>;
  readonly selectedIndex: number | null;
  readonly onSelectDiagnostic: (index: number) => void;
}

export function AnnotatedTextPane({
  rawText,
  diagnostics,
  selectedIndex,
  onSelectDiagnostic
}: AnnotatedTextPaneProps) {
  const indexed = diagnostics
    .map((diag, originalIndex) => ({ diag, originalIndex }))
    .sort((a, b) => a.diag.span.start - b.diag.span.start);

  const pieces: ReactNode[] = [];
  let cursor = 0;

  for (const { diag, originalIndex } of indexed) {
    const start = Math.max(0, Math.min(rawText.length, diag.span.start));
    const end = Math.max(start, Math.min(rawText.length, start + diag.span.length));
    if (start < cursor) continue;

    if (cursor < start) {
      pieces.push(rawText.slice(cursor, start));
    }

    const slice = rawText.slice(start, end);
    pieces.push(
      <mark
        key={`${diag.ruleId}-${start}-${originalIndex}`}
        className={styles.mark}
        data-channel={resolveDiagnosticChannel(diag.category)}
        data-selected={selectedIndex === originalIndex || undefined}
        onClick={() => onSelectDiagnostic(originalIndex)}
        title={`${diag.ruleId} [${start}..${end})`}
      >
        {slice.length > 0 ? slice : '▏'}
      </mark>
    );
    cursor = end;
  }

  if (cursor < rawText.length) {
    pieces.push(rawText.slice(cursor));
  }

  return <div className={styles.surface}>{pieces}</div>;
}
