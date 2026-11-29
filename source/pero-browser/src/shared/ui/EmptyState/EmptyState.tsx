import type { ReactNode } from 'react';
import { clsx } from 'clsx';
import styles from './EmptyState.module.css';

export interface EmptyStateProps {
  readonly icon?: ReactNode;
  readonly title: string;
  readonly description?: string;
  readonly action?: ReactNode;
  readonly layout?: 'page' | 'inline';
  readonly className?: string;
}

export function EmptyState({
  icon,
  title,
  description,
  action,
  layout = 'inline',
  className
}: EmptyStateProps) {
  return (
    <div className={clsx(styles.container, className)} data-layout={layout}>
      {icon && (
        <div className={styles.iconWrapper} aria-hidden="true">
          {icon}
        </div>
      )}
      <h3 className={styles.title}>{title}</h3>
      {description && <p className={styles.description}>{description}</p>}
      {action && <div className={styles.actionWrapper}>{action}</div>}
    </div>
  );
}
