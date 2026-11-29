import type { HTMLAttributes, Ref } from 'react';
import { clsx } from 'clsx';
import styles from './Card.module.css';

export interface CardProps extends HTMLAttributes<HTMLDivElement> {
  readonly ref?: Ref<HTMLDivElement>;
}

export function Card({ children, className, ref, ...props }: CardProps) {
  return (
    <div ref={ref} className={clsx(styles.card, className)} {...props}>
      {children}
    </div>
  );
}
