import type { Ref } from 'react';
import * as SwitchPrimitive from '@radix-ui/react-switch';
import { clsx } from 'clsx';
import styles from './Switch.module.css';

export interface SwitchProps extends Omit<SwitchPrimitive.SwitchProps, 'ref'> {
  readonly size?: 'sm' | 'md';
  readonly ref?: Ref<HTMLButtonElement>;
}

export function Switch({ size = 'md', className, ref, ...props }: SwitchProps) {
  return (
    <SwitchPrimitive.Root
      ref={ref}
      className={clsx(styles.root, className)}
      data-size={size}
      {...props}
    >
      <SwitchPrimitive.Thumb className={styles.thumb} />
    </SwitchPrimitive.Root>
  );
}
