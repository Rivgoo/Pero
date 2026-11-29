import { useState, type ReactNode } from 'react';
import { IconAlertTriangle, IconCheck, IconInfoCircle, IconShieldCheck, IconX } from '@tabler/icons-react';
import { Button, type ButtonVariant } from '../Button';
import { Modal, type DialogTone } from './Modal';
import styles from './ConfirmDialog.module.css';

export interface ConfirmDialogProps {
  readonly open: boolean;
  readonly onOpenChange: (open: boolean) => void;
  readonly tone?: DialogTone;
  readonly title: ReactNode;
  readonly description?: ReactNode;
  readonly consequences?: ReadonlyArray<string>;
  readonly confirmLabel?: string;
  readonly cancelLabel?: string;
  readonly confirmVariant?: ButtonVariant;
  readonly onConfirm: () => void | Promise<void>;
  readonly children?: ReactNode;
}

export function ConfirmDialog({
  open,
  onOpenChange,
  tone = 'warning',
  title,
  description,
  consequences,
  confirmLabel = 'Підтвердити',
  cancelLabel = 'Скасувати',
  confirmVariant,
  onConfirm,
  children
}: ConfirmDialogProps) {
  const [isLoading, setIsLoading] = useState(false);

  const resolvedVariant: ButtonVariant =
    confirmVariant ?? (tone === 'danger' ? 'destructive' : 'primary');

  const icon = (() => {
    switch (tone) {
      case 'danger':
      case 'warning':
        return <IconAlertTriangle size={20} />;
      case 'success':
        return <IconShieldCheck size={20} />;
      default:
        return <IconInfoCircle size={20} />;
    }
  })();

  const handleConfirm = async () => {
    if (isLoading) return;
    try {
      const result = onConfirm();
      if (result instanceof Promise) {
        setIsLoading(true);
        await result;
      }
      onOpenChange(false);
    } finally {
      setIsLoading(false);
    }
  };

  return (
    <Modal.Root open={open} onOpenChange={onOpenChange} preventClose={isLoading} size="sm">
      <Modal.Header title={title} description={description} icon={icon} tone={tone} />

      {(children || (consequences && consequences.length > 0)) && (
        <Modal.Body>
          {children}
          {consequences && consequences.length > 0 && (
            <div className={styles.consequenceBox} data-tone={tone}>
              <ul className={styles.consequenceList}>
                {consequences.map((item, idx) => (
                  <li key={idx}>{item}</li>
                ))}
              </ul>
            </div>
          )}
        </Modal.Body>
      )}

      <Modal.Footer>
        <Button
          variant="outline"
          size="sm"
          leftSlot={<IconX size={15} />}
          disabled={isLoading}
          onClick={() => onOpenChange(false)}
        >
          {cancelLabel}
        </Button>
        <Button
          variant={resolvedVariant}
          size="sm"
          leftSlot={<IconCheck size={15} />}
          isLoading={isLoading}
          onClick={() => {
            void handleConfirm();
          }}
        >
          {confirmLabel}
        </Button>
      </Modal.Footer>
    </Modal.Root>
  );
}
