import type { ButtonHTMLAttributes, ReactNode, Ref } from 'react';
import { clsx } from 'clsx';
import styles from './Button.module.css';

export type ButtonVariant =
  | 'primary'
  | 'secondary'
  | 'outline'
  | 'filled-outline'
  | 'ghost'
  | 'destructive';

export type ButtonSize = 'sm' | 'md' | 'lg';

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  readonly variant?: ButtonVariant;
  readonly size?: ButtonSize;
  readonly isLoading?: boolean;
  readonly leftSlot?: ReactNode;
  readonly rightSlot?: ReactNode;
  readonly disableAnimatePress?: boolean;
  readonly ref?: Ref<HTMLButtonElement>;
}

export function Button({
  children,
  variant = 'primary',
  size = 'md',
  isLoading = false,
  leftSlot,
  rightSlot,
  disableAnimatePress = false,
  className,
  disabled,
  type = 'button',
  ref,
  ...props
}: ButtonProps) {
  return (
    <button
      ref={ref}
      type={type}
      className={clsx(styles.button, className)}
      data-variant={variant}
      data-size={size}
      data-loading={isLoading || undefined}
      data-animate-press={!disableAnimatePress}
      disabled={isLoading || disabled}
      {...props}
    >
      <span className={styles.contentWrapper}>
        {leftSlot && (
          <span className={styles.slot} aria-hidden="true">
            {leftSlot}
          </span>
        )}
        <span className={styles.textNode}>{children}</span>
        {rightSlot && (
          <span className={styles.slot} aria-hidden="true">
            {rightSlot}
          </span>
        )}
      </span>

      {isLoading && (
        <span className={styles.loaderWrapper} aria-hidden="true">
          <span className={styles.spinner} />
        </span>
      )}
    </button>
  );
}
