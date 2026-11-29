import {
  useRef,
  useState,
  type KeyboardEvent as ReactKeyboardEvent,
  type PointerEvent as ReactPointerEvent
} from 'react';
import { clsx } from 'clsx';
import styles from './Slider.module.css';

export interface SliderProps {
  readonly value: number;
  readonly min: number;
  readonly max: number;
  readonly step?: number;
  readonly disabled?: boolean;
  readonly ariaLabel: string;
  readonly onChange: (value: number) => void;
  readonly className?: string;
}

const INSET_PX = 7;

function clampAndStep(raw: number, min: number, max: number, step: number): number {
  const stepped = min + Math.round((raw - min) / step) * step;
  return Math.max(min, Math.min(max, Number(stepped.toFixed(6))));
}

export function Slider({
  value,
  min,
  max,
  step = 1,
  disabled = false,
  ariaLabel,
  onChange,
  className
}: SliderProps) {
  const trackRef = useRef<HTMLDivElement | null>(null);
  const thumbRef = useRef<HTMLButtonElement | null>(null);
  const [isDragging, setIsDragging] = useState(false);

  const ratio = max > min ? Math.max(0, Math.min(1, (value - min) / (max - min))) : 0;

  const updateFromClientX = (clientX: number) => {
    const track = trackRef.current;
    if (!track || disabled) return;
    const rect = track.getBoundingClientRect();
    const usable = rect.width - 2 * INSET_PX;
    if (usable <= 0) return;

    const nextRatio = Math.max(0, Math.min(1, (clientX - (rect.left + INSET_PX)) / usable));
    const nextValue = clampAndStep(min + nextRatio * (max - min), min, max, step);
    if (nextValue !== value) {
      onChange(nextValue);
    }
  };

  const handlePointerDown = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (disabled || event.button !== 0) return;
    event.preventDefault();
    thumbRef.current?.focus();
    try {
      thumbRef.current?.setPointerCapture(event.pointerId);
    } catch {
      // Pointer capture may fail in synthetic test environments
    }
    setIsDragging(true);
    updateFromClientX(event.clientX);
  };

  const handlePointerMove = (event: ReactPointerEvent<HTMLButtonElement>) => {
    if (!isDragging || disabled) return;
    updateFromClientX(event.clientX);
  };

  const handlePointerUp = (event: ReactPointerEvent<HTMLButtonElement>) => {
    if (!isDragging) return;
    try {
      event.currentTarget.releasePointerCapture(event.pointerId);
    } catch {
      // Ignore if capture already released
    }
    setIsDragging(false);
  };

  const handleKeyDown = (event: ReactKeyboardEvent<HTMLButtonElement>) => {
    if (disabled) return;
    let next = value;

    if (event.key === 'ArrowRight' || event.key === 'ArrowUp') {
      event.preventDefault();
      next = clampAndStep(value + step, min, max, step);
    } else if (event.key === 'ArrowLeft' || event.key === 'ArrowDown') {
      event.preventDefault();
      next = clampAndStep(value - step, min, max, step);
    } else if (event.key === 'Home') {
      event.preventDefault();
      next = min;
    } else if (event.key === 'End') {
      event.preventDefault();
      next = max;
    }

    if (next !== value) {
      onChange(next);
    }
  };

  const positionCalc = `calc(${INSET_PX}px + ${ratio} * (100% - ${INSET_PX * 2}px))`;
  const rangeWidth = ratio <= 0.001 ? '0%' : ratio >= 0.999 ? '100%' : positionCalc;

  return (
    <div
      className={clsx(styles.sliderRoot, className)}
      data-disabled={disabled || undefined}
      onPointerDown={handlePointerDown}
    >
      <div ref={trackRef} className={styles.track}>
        <div className={styles.range} style={{ width: rangeWidth }} />
        <button
          ref={thumbRef}
          type="button"
          role="slider"
          tabIndex={disabled ? -1 : 0}
          aria-label={ariaLabel}
          aria-valuemin={min}
          aria-valuemax={max}
          aria-valuenow={value}
          aria-disabled={disabled}
          className={styles.thumb}
          data-dragging={isDragging || undefined}
          style={{ left: positionCalc }}
          onPointerMove={handlePointerMove}
          onPointerUp={handlePointerUp}
          onPointerCancel={handlePointerUp}
          onKeyDown={handleKeyDown}
        />
      </div>
    </div>
  );
}
