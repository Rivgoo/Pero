import type { ButtonHTMLAttributes, Ref } from 'react';
import { clsx } from 'clsx';
import styles from './ActionCard.module.css';

export interface ActionCardProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  readonly ref?: Ref<HTMLButtonElement>;
}

export function ActionCard({ children, className, type = 'button', ref, ...props }: ActionCardProps) {
  return (
    <button ref={ref} type={type} className={clsx(styles.actionCard, className)} {...props}>
      {children}
    </button>
  );
}
