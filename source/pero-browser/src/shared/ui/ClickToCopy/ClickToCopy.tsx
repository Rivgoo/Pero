import { useState, type MouseEvent, type ReactNode } from 'react';
import { IconCheck, IconCopy } from '@tabler/icons-react';
import { clsx } from 'clsx';
import { useToastStore } from '../Toast/toastStore';
import { Tooltip } from '../Tooltip';
import styles from './ClickToCopy.module.css';

export interface ClickToCopyProps {
  readonly value: string;
  readonly displayValue?: ReactNode;
  readonly successMessage?: string;
  readonly ariaLabel?: string;
  readonly mono?: boolean;
  readonly className?: string;
}

export function ClickToCopy({
  value,
  displayValue,
  successMessage,
  ariaLabel,
  mono = false,
  className
}: ClickToCopyProps) {
  const [copied, setCopied] = useState(false);
  const addToast = useToastStore((s) => s.addToast);

  const handleCopy = (event: MouseEvent<HTMLButtonElement>) => {
    event.stopPropagation();
    event.preventDefault();

    navigator.clipboard
      .writeText(value)
      .then(() => {
        setCopied(true);
        const compact = value.length > 36 ? `${value.slice(0, 18)}…${value.slice(-10)}` : value;
        addToast({
          variant: 'success',
          message: successMessage ?? `Скопійовано: ${compact}`
        });
        window.setTimeout(() => setCopied(false), 1800);
      })
      .catch(() => {
        addToast({
          variant: 'error',
          message: 'Не вдалося скопіювати до буфера обміну.'
        });
      });
  };

  return (
    <Tooltip.Root>
      <Tooltip.Trigger asChild>
        <button
          type="button"
          className={clsx(styles.wrapper, className)}
          data-mono={mono || undefined}
          onClick={handleCopy}
          aria-label={ariaLabel ?? `Скопіювати ${value}`}
        >
          <span className={styles.text}>{displayValue ?? value}</span>
          <span className={styles.iconWrapper} data-copied={copied || undefined} aria-hidden="true">
            {copied ? <IconCheck size={14} /> : <IconCopy size={14} />}
          </span>
        </button>
      </Tooltip.Trigger>
      <Tooltip.Content side="top">
        {copied ? 'Скопійовано' : `Скопіювати: ${value}`}
      </Tooltip.Content>
    </Tooltip.Root>
  );
}
