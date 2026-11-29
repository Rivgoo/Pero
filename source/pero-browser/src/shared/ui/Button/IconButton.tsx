import type { ButtonHTMLAttributes, ReactNode, Ref } from 'react';
import { clsx } from 'clsx';
import type { ButtonSize, ButtonVariant } from './Button';
import styles from './Button.module.css';

export interface IconButtonProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'children'> {
  readonly icon: ReactNode;
  readonly 'aria-label': string;
  readonly variant?: ButtonVariant;
  readonly size?: ButtonSize;
  readonly isLoading?: boolean;
  readonly disableAnimatePress?: boolean;
  readonly ref?: Ref<HTMLButtonElement>;
}

export function IconButton({
  icon,
  variant = 'ghost',
  size = 'md',
  isLoading = false,
  disableAnimatePress = false,
  className,
  disabled,
  type = 'button',
  ref,
  ...props
}: IconButtonProps) {
  return (
    <button
      ref={ref}
      type={type}
      className={clsx(styles.button, styles.iconButton, className)}
      data-variant={variant}
      data-size={size}
      data-loading={isLoading || undefined}
      data-animate-press={!disableAnimatePress}
      disabled={isLoading || disabled}
      {...props}
    >
      <span className={styles.contentWrapper} aria-hidden="true">
        {icon}
      </span>

      {isLoading && (
        <span className={styles.loaderWrapper} aria-hidden="true">
          <span className={styles.spinner} />
        </span>
      )}
    </button>
  );
}
