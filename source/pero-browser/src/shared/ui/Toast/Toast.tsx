import { useEffect, useRef, useState, type AnimationEvent, type PointerEvent } from 'react';
import { IconAlertTriangle, IconCheck, IconInfoCircle, IconX } from '@tabler/icons-react';
import { clsx } from 'clsx';
import { Button, IconButton } from '../Button';
import { useToastStore, type ToastData } from './toastStore';
import styles from './Toast.module.css';

const EXIT_ANIMATION_MS = 180;

export interface ToastProps {
  readonly toast: ToastData;
}

export function Toast({ toast }: ToastProps) {
  const removeToast = useToastStore((s) => s.removeToast);
  const [isExiting, setIsExiting] = useState(false);

  const dismissTimerRef = useRef<number | null>(null);
  const fallbackTimerRef = useRef<number | null>(null);

  const { id, variant, message, description, action, duration = 4500 } = toast;

  const clearTimers = () => {
    if (dismissTimerRef.current !== null) {
      window.clearTimeout(dismissTimerRef.current);
      dismissTimerRef.current = null;
    }
    if (fallbackTimerRef.current !== null) {
      window.clearTimeout(fallbackTimerRef.current);
      fallbackTimerRef.current = null;
    }
  };

  const triggerClose = () => {
    if (isExiting) return;
    setIsExiting(true);
    fallbackTimerRef.current = window.setTimeout(() => {
      removeToast(id);
    }, EXIT_ANIMATION_MS + 60);
  };

  const scheduleAutoDismiss = () => {
    if (duration === Number.POSITIVE_INFINITY) return;
    if (dismissTimerRef.current !== null) {
      window.clearTimeout(dismissTimerRef.current);
    }
    dismissTimerRef.current = window.setTimeout(triggerClose, duration);
  };

  useEffect(() => {
    scheduleAutoDismiss();
    return clearTimers;
  }, [duration, id]);

  const handleAnimationEnd = (event: AnimationEvent<HTMLDivElement>) => {
    if (event.target !== event.currentTarget) return;
    if (isExiting) {
      clearTimers();
      removeToast(id);
    }
  };

  const handlePointerEnter = (event: PointerEvent<HTMLDivElement>) => {
    if (event.pointerType === 'mouse' && dismissTimerRef.current !== null) {
      window.clearTimeout(dismissTimerRef.current);
      dismissTimerRef.current = null;
    }
  };

  const handlePointerLeave = (event: PointerEvent<HTMLDivElement>) => {
    if (event.pointerType === 'mouse' && !isExiting) {
      scheduleAutoDismiss();
    }
  };

  const icon = (() => {
    switch (variant) {
      case 'success':
        return <IconCheck size={18} aria-hidden="true" />;
      case 'error':
        return <IconX size={18} aria-hidden="true" />;
      case 'warning':
        return <IconAlertTriangle size={18} aria-hidden="true" />;
      case 'info':
        return <IconInfoCircle size={18} aria-hidden="true" />;
    }
  })();

  return (
    <div
      className={clsx(styles.toast, isExiting && styles.toastExit)}
      data-variant={variant}
      onPointerEnter={handlePointerEnter}
      onPointerLeave={handlePointerLeave}
      onAnimationEnd={handleAnimationEnd}
      role={variant === 'error' ? 'alert' : 'status'}
      aria-live={variant === 'error' ? 'assertive' : 'polite'}
    >
      <div className={styles.icon} data-variant={variant} aria-hidden="true">
        {icon}
      </div>

      <div className={styles.content}>
        <p className={styles.message}>{message}</p>
        {description && <p className={styles.description}>{description}</p>}
        {action && (
          <Button
            variant="outline"
            size="sm"
            className={styles.actionBtn}
            onClick={() => {
              action.onClick();
              triggerClose();
            }}
          >
            {action.label}
          </Button>
        )}
      </div>

      <IconButton
        icon={<IconX size={15} />}
        aria-label="Закрити сповіщення"
        variant="ghost"
        size="sm"
        className={styles.closeBtn}
        onClick={triggerClose}
      />
    </div>
  );
}
