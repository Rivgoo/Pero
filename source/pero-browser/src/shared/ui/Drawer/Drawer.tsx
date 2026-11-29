import type { HTMLAttributes, ReactNode } from 'react';
import * as DialogPrimitive from '@radix-ui/react-dialog';
import { IconX } from '@tabler/icons-react';
import { clsx } from 'clsx';
import { IconButton } from '../Button';
import styles from './Drawer.module.css';

export interface DrawerRootProps {
  readonly open: boolean;
  readonly onOpenChange: (open: boolean) => void;
  readonly side?: 'left' | 'right';
  readonly title: string;
  readonly description?: string;
  readonly children: ReactNode;
  readonly className?: string;
}

export const Drawer = {
  Root({
    open,
    onOpenChange,
    side = 'right',
    title,
    description,
    children,
    className
  }: DrawerRootProps) {
    return (
      <DialogPrimitive.Root open={open} onOpenChange={onOpenChange}>
        <DialogPrimitive.Portal>
          <DialogPrimitive.Overlay className={styles.overlay} />
          <DialogPrimitive.Content
            className={clsx(styles.content, className)}
            data-side={side}
            onPointerDownOutside={(event) => {
              const target = event.target as HTMLElement | null;
              if (target?.closest('[data-portal-content="true"], [role="listbox"]')) {
                event.preventDefault();
              }
            }}
          >
            <div className={styles.header}>
              <div>
                <DialogPrimitive.Title className={styles.headerTitle}>
                  {title}
                </DialogPrimitive.Title>
                {description && (
                  <DialogPrimitive.Description className={styles.headerDesc}>
                    {description}
                  </DialogPrimitive.Description>
                )}
              </div>
              <DialogPrimitive.Close asChild>
                <IconButton
                  icon={<IconX size={18} />}
                  aria-label="Закрити панель"
                  variant="ghost"
                  size="sm"
                />
              </DialogPrimitive.Close>
            </div>
            {children}
          </DialogPrimitive.Content>
        </DialogPrimitive.Portal>
      </DialogPrimitive.Root>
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
