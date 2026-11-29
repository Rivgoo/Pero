import { createContext, use, type HTMLAttributes, type ReactNode } from 'react';
import * as DialogPrimitive from '@radix-ui/react-dialog';
import { IconX } from '@tabler/icons-react';
import { clsx } from 'clsx';
import { IconButton } from '../Button';
import styles from './Modal.module.css';

export type DialogTone = 'neutral' | 'info' | 'warning' | 'danger' | 'success';

interface ModalContextValue {
  readonly close: () => void;
  readonly preventClose: boolean;
}

const ModalContext = createContext<ModalContextValue | null>(null);

export interface ModalRootProps {
  readonly open: boolean;
  readonly onOpenChange: (open: boolean) => void;
  readonly size?: 'sm' | 'md' | 'lg';
  readonly preventClose?: boolean;
  readonly children: ReactNode;
  readonly className?: string;
}

export interface ModalHeaderProps {
  readonly title: ReactNode;
  readonly description?: ReactNode;
  readonly icon?: ReactNode;
  readonly tone?: DialogTone;
  readonly showCloseButton?: boolean;
}

export const Modal = {
  Root({
    open,
    onOpenChange,
    size = 'sm',
    preventClose = false,
    children,
    className
  }: ModalRootProps) {
    const close = () => {
      if (!preventClose) {
        onOpenChange(false);
      }
    };

    return (
      <DialogPrimitive.Root
        open={open}
        onOpenChange={(next) => {
          if (!next && preventClose) return;
          onOpenChange(next);
        }}
      >
        <DialogPrimitive.Portal>
          <DialogPrimitive.Overlay className={styles.overlay} />
          <DialogPrimitive.Content
            className={clsx(styles.content, className)}
            data-size={size}
            onEscapeKeyDown={(e) => {
              if (preventClose) e.preventDefault();
            }}
            onPointerDownOutside={(e) => {
              if (preventClose) e.preventDefault();
            }}
          >
            <ModalContext value={{ close, preventClose }}>{children}</ModalContext>
          </DialogPrimitive.Content>
        </DialogPrimitive.Portal>
      </DialogPrimitive.Root>
    );
  },

  Header({
    title,
    description,
    icon,
    tone = 'neutral',
    showCloseButton = true
  }: ModalHeaderProps) {
    const ctx = use(ModalContext);
    if (!ctx) throw new Error('Modal.Header must be rendered inside Modal.Root');

    return (
      <div className={styles.header}>
        <div className={styles.headerLeft}>
          {icon && (
            <div className={styles.iconWrap} data-tone={tone} aria-hidden="true">
              {icon}
            </div>
          )}
          <div className={styles.headerText}>
            <DialogPrimitive.Title className={styles.title}>{title}</DialogPrimitive.Title>
            {description && (
              <DialogPrimitive.Description className={styles.description}>
                {description}
              </DialogPrimitive.Description>
            )}
          </div>
        </div>

        {showCloseButton && !ctx.preventClose && (
          <IconButton
            icon={<IconX size={18} />}
            aria-label="Закрити вікно"
            variant="ghost"
            size="sm"
            onClick={ctx.close}
          />
        )}
      </div>
    );
  },

  Body({ children, className, ...props }: HTMLAttributes<HTMLDivElement>) {
    return (
      <div className={clsx(styles.body, className)} {...props}>
        {children}
      </div>
    );
  },

  Footer({ children, className, ...props }: HTMLAttributes<HTMLDivElement>) {
    return (
      <div className={clsx(styles.footer, className)} {...props}>
        {children}
      </div>
    );
  }
};
