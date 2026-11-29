import type { HTMLAttributes, ReactNode } from 'react';
import { clsx } from 'clsx';
import styles from './Badge.module.css';

export type BadgeVariant =
  | 'default'
  | 'success'
  | 'warning'
  | 'error'
  | 'accent'
  | 'secondary'
  | 'spelling'
  | 'grammar'
  | 'mechanics'
  | 'style';

export interface BadgeProps extends HTMLAttributes<HTMLSpanElement> {
  readonly variant?: BadgeVariant;
  readonly icon?: ReactNode;
  readonly uppercase?: boolean;
}

export function Badge({
  children,
  variant = 'default',
  icon,
  uppercase = false,
  className,
  ...props
}: BadgeProps) {
  return (
    <span
      className={clsx(styles.badge, className)}
      data-variant={variant}
      data-uppercase={uppercase || undefined}
      {...props}
    >
      {icon && (
        <span className={styles.iconSlot} aria-hidden="true">
          {icon}
        </span>
      )}
      {children}
    </span>
  );
}
