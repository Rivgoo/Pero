import { useEffect, useRef, useState, type ReactNode } from 'react';
import { clsx } from 'clsx';
import styles from './FilterPillsBar.module.css';

export type FilterPillTone = 'default' | 'accent' | 'secondary' | 'danger' | 'warning' | 'success';

export interface FilterPillItem<T extends string = string> {
  readonly id: T;
  readonly label: ReactNode;
  readonly icon?: ReactNode;
  readonly count?: number | string;
  readonly tone?: FilterPillTone;
  readonly disabled?: boolean;
}

export interface FilterPillsBarProps<T extends string = string> {
  readonly items: ReadonlyArray<FilterPillItem<T>>;
  readonly activeId: T;
  readonly onChange: (id: T) => void;
  readonly ariaLabel?: string;
  readonly role?: 'tablist' | 'radiogroup';
  readonly className?: string;
}

export function FilterPillsBar<T extends string = string>({
  items,
  activeId,
  onChange,
  ariaLabel = 'Фільтри',
  role = 'tablist',
  className
}: FilterPillsBarProps<T>) {
  const rowRef = useRef<HTMLDivElement | null>(null);
  const [fadeState, setFadeState] = useState<'none' | 'left' | 'right' | 'both'>('none');

  const updateScrollFade = () => {
    const el = rowRef.current;
    if (!el) return;
    const maxScroll = el.scrollWidth - el.clientWidth;
    if (maxScroll <= 2) {
      setFadeState('none');
      return;
    }

    const canLeft = el.scrollLeft > 4;
    const canRight = el.scrollLeft < maxScroll - 4;
    if (canLeft && canRight) setFadeState('both');
    else if (canLeft) setFadeState('left');
    else if (canRight) setFadeState('right');
    else setFadeState('none');
  };

  useEffect(() => {
    updateScrollFade();
    const el = rowRef.current;
    if (!el || typeof ResizeObserver === 'undefined') return;

    const ro = new ResizeObserver(updateScrollFade);
    ro.observe(el);
    return () => ro.disconnect();
  }, [items.length]);

  const itemRole = role === 'radiogroup' ? 'radio' : 'tab';

  return (
    <div className={clsx(styles.wrapper, className)} data-fade={fadeState}>
      <div
        ref={rowRef}
        className={styles.row}
        role={role}
        aria-label={ariaLabel}
        onScroll={updateScrollFade}
      >
        {items.map((item) => {
          const isActive = item.id === activeId;
          return (
            <button
              key={item.id}
              type="button"
              role={itemRole}
              aria-selected={itemRole === 'tab' ? isActive : undefined}
              aria-checked={itemRole === 'radio' ? isActive : undefined}
              data-active={isActive || undefined}
              data-tone={item.tone ?? 'default'}
              disabled={item.disabled}
              className={styles.pill}
              onClick={() => onChange(item.id)}
            >
              {item.icon}
              <span>{item.label}</span>
              {item.count !== undefined && <span className={styles.pillCount}>{item.count}</span>}
            </button>
          );
        })}
      </div>
    </div>
  );
}
