import type { CSSProperties, ReactNode } from 'react';
import { clsx } from 'clsx';
import styles from './SectionCard.module.css';

export type SectionCardTone = 'default' | 'accent' | 'secondary' | 'warning' | 'danger' | 'success';

export interface SectionCardProps {
  readonly title: ReactNode;
  readonly description?: ReactNode;
  readonly icon?: ReactNode;
  readonly iconTone?: SectionCardTone;
  readonly headerActions?: ReactNode;
  readonly badge?: ReactNode;
  readonly children?: ReactNode;
  readonly footer?: ReactNode;
  readonly className?: string;
  readonly style?: CSSProperties;
}

export function SectionCard({
  title,
  description,
  icon,
  iconTone = 'accent',
  headerActions,
  badge,
  children,
  footer,
  className,
  style
}: SectionCardProps) {
  return (
    <section className={clsx(styles.sectionCard, className)} style={style}>
      <header className={styles.headerRow}>
        <div className={styles.headerLeft}>
          {icon && (
            <div className={styles.iconBadge} data-tone={iconTone} aria-hidden="true">
              {icon}
            </div>
          )}
          <div className={styles.headerText}>
            <div className={styles.titleRow}>
              <h3 className={styles.title}>{title}</h3>
              {badge}
            </div>
            {description && <p className={styles.description}>{description}</p>}
          </div>
        </div>

        {headerActions && <div className={styles.headerActions}>{headerActions}</div>}
      </header>

      {children && <div className={styles.content}>{children}</div>}
      {footer && <footer className={styles.footer}>{footer}</footer>}
    </section>
  );
}
