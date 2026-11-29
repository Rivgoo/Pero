import type { ElementType, HTMLAttributes } from 'react';
import { clsx } from 'clsx';

export type TextVariant = 'lead' | 'body' | 'body-sm' | 'micro' | 'eyebrow';
export type TextColor =
  | 'primary'
  | 'secondary'
  | 'tertiary'
  | 'accent'
  | 'error'
  | 'success'
  | 'warning';

export interface TextProps extends HTMLAttributes<HTMLElement> {
  readonly as?: ElementType;
  readonly variant?: TextVariant;
  readonly color?: TextColor;
  readonly truncate?: boolean;
  readonly lineClamp?: 2 | 3;
  readonly tabularNums?: boolean;
  readonly measure?: 'readable' | 'compact';
}

export function Text({
  as: Component = 'p',
  variant = 'body',
  color,
  truncate,
  lineClamp,
  tabularNums,
  measure,
  className,
  children,
  ...props
}: TextProps) {
  return (
    <Component
      className={clsx(
        `text-${variant}`,
        color && `text-color-${color}`,
        truncate && 'truncate',
        lineClamp && `line-clamp-${lineClamp}`,
        tabularNums && 'tabular-nums',
        measure && `measure-${measure}`,
        className
      )}
      {...props}
    >
      {children}
    </Component>
  );
}
