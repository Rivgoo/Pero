import type { HTMLAttributes } from 'react';
import { clsx } from 'clsx';

export type HeadingTag = 'h1' | 'h2' | 'h3' | 'h4' | 'h5' | 'h6';
export type HeadingVariant = 'display' | 'h1' | 'h2' | 'h3' | 'h4' | 'body';

export interface HeadingProps extends HTMLAttributes<HTMLHeadingElement> {
  readonly as?: HeadingTag;
  readonly variant?: HeadingVariant;
  readonly truncate?: boolean;
}

export function Heading({
  as = 'h2',
  variant,
  truncate,
  className,
  children,
  ...props
}: HeadingProps) {
  const Component = as;
  const resolvedVariant: HeadingVariant =
    variant ?? (as === 'h5' || as === 'h6' ? 'h4' : as);

  return (
    <Component
      className={clsx(`text-${resolvedVariant}`, truncate && 'truncate', className)}
      {...props}
    >
      {children}
    </Component>
  );
}
