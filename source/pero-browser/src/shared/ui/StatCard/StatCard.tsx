import type { ReactNode } from 'react';
import { clsx } from 'clsx';
import styles from './StatCard.module.css';

export type StatCardTone = 'default' | 'success' | 'warning' | 'danger' | 'accent' | 'secondary';

export interface StatCardProps {
  readonly label: ReactNode;
  readonly value: ReactNode;
  readonly icon?: ReactNode;
  readonly tone?: StatCardTone;
  readonly highlight?: boolean;
  readonly size?: 'sm' | 'md';
  readonly className?: string;
  readonly children?: ReactNode;
}

export function StatCard({
  label,
  value,
  icon,
  tone = 'default',
  highlight = false,
  size = 'md',
  className,
  children
}: StatCardProps) {
  return (
    <article
      className={clsx(styles.statCard, className)}
      data-highlight={highlight || undefined}
      data-size={size}
    >
      <div className={styles.headerRow}>
        <span className={styles.label}>{label}</span>
        {icon && (
          <span className={styles.icon} aria-hidden="true">
            {icon}
          </span>
        )}
      </div>

      <div className={styles.valueRow}>
        <data className={styles.value} data-tone={tone}>
          {value}
        </data>
      </div>

      {children && <div className={styles.footer}>{children}</div>}
    </article>
  );
}
