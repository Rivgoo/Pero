import type { KeyboardEvent, ReactNode } from 'react';
import { clsx } from 'clsx';
import styles from './SegmentedControl.module.css';

export type SegmentVariant = 'default' | 'accent';

export interface SegmentOption<T extends string> {
  readonly label: string;
  readonly value: T;
  readonly icon?: ReactNode;
  readonly badge?: ReactNode;
  readonly variant?: SegmentVariant;
  readonly disabled?: boolean;
}

export interface SegmentedControlProps<T extends string> {
  readonly options: ReadonlyArray<SegmentOption<T>>;
  readonly value: T;
  readonly onChange: (value: T) => void;
  readonly ariaLabel: string;
  readonly size?: 'sm' | 'md';
  readonly fullWidth?: boolean;
  readonly className?: string;
}

export function SegmentedControl<T extends string>({
  options,
  value,
  onChange,
  ariaLabel,
  size = 'md',
  fullWidth = true,
  className
}: SegmentedControlProps<T>) {
  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    let nextIndex = index;
    if (event.key === 'ArrowRight' || event.key === 'ArrowDown') {
      event.preventDefault();
      nextIndex = (index + 1) % options.length;
    } else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') {
      event.preventDefault();
      nextIndex = (index - 1 + options.length) % options.length;
    }

    const candidate = options[nextIndex];
    if (nextIndex !== index && candidate && !candidate.disabled) {
      onChange(candidate.value);
    }
  };

  return (
    <div
      className={clsx(styles.container, className)}
      role="radiogroup"
      aria-label={ariaLabel}
      data-size={size}
      data-full-width={fullWidth ? 'true' : 'false'}
    >
      {options.map((option, index) => {
        const isActive = option.value === value;
        return (
          <button
            key={option.value}
            type="button"
            role="radio"
            aria-checked={isActive}
            disabled={option.disabled}
            className={styles.segment}
            data-active={isActive || undefined}
            data-variant={option.variant ?? 'default'}
            tabIndex={isActive ? 0 : -1}
            onClick={() => onChange(option.value)}
            onKeyDown={(e) => handleKeyDown(e, index)}
          >
            {option.icon && (
              <span className={styles.iconSlot} aria-hidden="true">
                {option.icon}
              </span>
            )}
            <span>{option.label}</span>
            {option.badge !== undefined && option.badge !== null && (
              <span className={styles.badge}>{option.badge}</span>
            )}
          </button>
        );
      })}
    </div>
  );
}
