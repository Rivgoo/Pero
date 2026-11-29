import {
  useId,
  useRef,
  type InputHTMLAttributes,
  type MutableRefObject,
  type ReactNode,
  type Ref
} from 'react';
import { clsx } from 'clsx';
import styles from './Input.module.css';

export interface InputProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'prefix'> {
  readonly label?: string;
  readonly error?: string;
  readonly helperText?: string;
  readonly leftSlot?: ReactNode;
  readonly rightSlot?: ReactNode;
  readonly ref?: Ref<HTMLInputElement>;
}

export function Input({
  label,
  error,
  helperText,
  leftSlot,
  rightSlot,
  className,
  id,
  disabled,
  ref,
  ...props
}: InputProps) {
  const generatedId = useId();
  const inputId = id ?? generatedId;
  const internalRef = useRef<HTMLInputElement | null>(null);

  const mergedRef = (node: HTMLInputElement | null) => {
    internalRef.current = node;
    if (typeof ref === 'function') {
      ref(node);
    } else if (ref) {
      (ref as MutableRefObject<HTMLInputElement | null>).current = node;
    }
  };

  const describedById = error
    ? `${inputId}-error`
    : helperText
      ? `${inputId}-helper`
      : undefined;

  return (
    <div className={clsx(styles.wrapper, className)}>
      {label && (
        <label htmlFor={inputId} className={styles.label}>
          {label}
        </label>
      )}

      <div
        className={styles.inputContainer}
        data-error={Boolean(error)}
        data-disabled={Boolean(disabled)}
        onClick={() => internalRef.current?.focus()}
      >
        {leftSlot && <div className={styles.slot}>{leftSlot}</div>}

        <input
          ref={mergedRef}
          id={inputId}
          disabled={disabled}
          className={styles.input}
          aria-invalid={Boolean(error)}
          aria-describedby={describedById}
          {...props}
        />

        {rightSlot && <div className={styles.slot}>{rightSlot}</div>}
      </div>

      {helperText && !error && (
        <span id={`${inputId}-helper`} className={styles.helperText}>
          {helperText}
        </span>
      )}

      {error && (
        <span id={`${inputId}-error`} className={styles.errorText} role="alert" aria-live="polite">
          {error}
        </span>
      )}
    </div>
  );
}
