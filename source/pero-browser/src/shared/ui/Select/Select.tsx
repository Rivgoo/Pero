import {
  useEffect,
  useId,
  useRef,
  useState,
  type CSSProperties,
  type KeyboardEvent,
  type ReactNode
} from 'react';
import { createPortal } from 'react-dom';
import { IconCheck, IconChevronDown } from '@tabler/icons-react';
import { clsx } from 'clsx';
import styles from './Select.module.css';

export interface SelectOption<T extends string = string> {
  readonly label: string;
  readonly value: T;
  readonly icon?: ReactNode;
  readonly disabled?: boolean;
}

export interface SelectProps<T extends string = string> {
  readonly label?: string;
  readonly error?: string;
  readonly options: ReadonlyArray<SelectOption<T>>;
  readonly value: T;
  readonly onChange: (value: T) => void;
  readonly placeholder?: string;
  readonly disabled?: boolean;
  readonly size?: 'sm' | 'md';
  readonly ariaLabel?: string;
  readonly className?: string;
}

export function Select<T extends string = string>({
  label,
  error,
  options,
  value,
  onChange,
  placeholder = 'Оберіть варіант…',
  disabled = false,
  size = 'md',
  ariaLabel,
  className
}: SelectProps<T>) {
  const listboxId = useId();
  const [open, setOpen] = useState(false);
  const [highlightedIdx, setHighlightedIdx] = useState(0);
  const [positionStyles, setPositionStyles] = useState<CSSProperties>({});

  const triggerRef = useRef<HTMLButtonElement | null>(null);
  const contentRef = useRef<HTMLDivElement | null>(null);

  const selectedOption = options.find((opt) => opt.value === value);

  const openMenu = () => {
    if (disabled || !triggerRef.current) return;
    const rect = triggerRef.current.getBoundingClientRect();
    const spaceBelow = window.innerHeight - rect.bottom - 8;
    const spaceAbove = rect.top - 8;
    const opensBelow = spaceBelow >= 180 || spaceBelow >= spaceAbove;
    const maxHeight = Math.min(280, Math.max(120, opensBelow ? spaceBelow : spaceAbove));

    const width = Math.max(160, rect.width);
    const left = Math.max(8, Math.min(rect.left, window.innerWidth - width - 8));

    setPositionStyles({
      position: 'fixed',
      left: `${left}px`,
      top: opensBelow ? `${rect.bottom + 4}px` : undefined,
      bottom: !opensBelow ? `${window.innerHeight - rect.top + 4}px` : undefined,
      width: `${width}px`,
      maxHeight: `${maxHeight}px`
    });

    const currentIdx = options.findIndex((o) => o.value === value);
    setHighlightedIdx(currentIdx >= 0 ? currentIdx : 0);
    setOpen(true);
  };

  const closeMenu = () => {
    setOpen(false);
  };

  useEffect(() => {
    if (!open) return;

    const handlePointerDown = (event: PointerEvent) => {
      const target = event.target as Node;
      if (
        !document.body.contains(target) ||
        triggerRef.current?.contains(target) ||
        contentRef.current?.contains(target)
      ) {
        return;
      }
      closeMenu();
    };

    const handleScrollOrResize = (event: Event) => {
      if (event.type === 'scroll' && contentRef.current?.contains(event.target as Node)) {
        return;
      }
      closeMenu();
    };

    document.addEventListener('pointerdown', handlePointerDown);
    window.addEventListener('resize', handleScrollOrResize);
    window.addEventListener('scroll', handleScrollOrResize, true);

    return () => {
      document.removeEventListener('pointerdown', handlePointerDown);
      window.removeEventListener('resize', handleScrollOrResize);
      window.removeEventListener('scroll', handleScrollOrResize, true);
    };
  }, [open]);

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    if (disabled) return;

    if (!open) {
      if (event.key === 'ArrowDown' || event.key === 'ArrowUp' || event.key === 'Enter' || event.key === ' ') {
        event.preventDefault();
        openMenu();
      }
      return;
    }

    if (event.key === 'ArrowDown') {
      event.preventDefault();
      setHighlightedIdx((prev) => (prev + 1) % Math.max(1, options.length));
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      setHighlightedIdx((prev) => (prev - 1 + options.length) % Math.max(1, options.length));
    } else if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault();
      const target = options[highlightedIdx];
      if (target && !target.disabled) {
        onChange(target.value);
        closeMenu();
        triggerRef.current?.focus();
      }
    } else if (event.key === 'Escape') {
      event.preventDefault();
      closeMenu();
      triggerRef.current?.focus();
    } else if (event.key === 'Tab') {
      closeMenu();
    }
  };

  return (
    <div className={clsx(styles.wrapper, className)}>
      {label && <label className={styles.label}>{label}</label>}

      <button
        ref={triggerRef}
        type="button"
        role="combobox"
        aria-expanded={open}
        aria-haspopup="listbox"
        aria-controls={listboxId}
        aria-label={ariaLabel ?? label ?? placeholder}
        disabled={disabled}
        data-size={size}
        data-error={Boolean(error) || undefined}
        className={styles.trigger}
        onClick={() => (open ? closeMenu() : openMenu())}
        onKeyDown={handleKeyDown}
      >
        <span className={clsx(styles.valueText, !selectedOption && styles.placeholderText)}>
          {selectedOption?.label ?? placeholder}
        </span>
        <span className={styles.chevron} data-open={open || undefined} aria-hidden="true">
          <IconChevronDown size={15} />
        </span>
      </button>

      {open &&
        typeof document !== 'undefined' &&
        createPortal(
          <div
            ref={contentRef}
            id={listboxId}
            role="listbox"
            className={styles.content}
            style={positionStyles}
            data-portal-content="true"
          >
            <div className={styles.viewport}>
              {options.map((opt, idx) => {
                const isSelected = opt.value === value;
                return (
                  <button
                    key={opt.value}
                    type="button"
                    role="option"
                    aria-selected={isSelected}
                    disabled={opt.disabled}
                    data-state={isSelected ? 'checked' : 'unchecked'}
                    data-highlighted={idx === highlightedIdx || undefined}
                    className={styles.item}
                    onMouseEnter={() => setHighlightedIdx(idx)}
                    onClick={() => {
                      if (opt.disabled) return;
                      onChange(opt.value);
                      closeMenu();
                      triggerRef.current?.focus();
                    }}
                  >
                    <span className={styles.itemContent}>
                      {opt.icon && <span aria-hidden="true">{opt.icon}</span>}
                      <span className={styles.itemText}>{opt.label}</span>
                    </span>
                    {isSelected && (
                      <span className={styles.checkIcon} aria-hidden="true">
                        <IconCheck size={14} stroke={2.5} />
                      </span>
                    )}
                  </button>
                );
              })}
            </div>
          </div>,
          document.body
        )}

      {error && (
        <span className={styles.errorText} role="alert">
          {error}
        </span>
      )}
    </div>
  );
}
