import type { SVGProps } from 'react';
import { clsx } from 'clsx';

export type PeroLogoSize = 'xs' | 'sm' | 'md' | 'lg' | 'xl';

export interface PeroLogoProps extends Omit<SVGProps<SVGSVGElement>, 'viewBox'> {
  readonly size?: PeroLogoSize;
}

const SIZE_MAP: Readonly<Record<PeroLogoSize, number>> = {
  xs: 18,
  sm: 22,
  md: 28,
  lg: 36,
  xl: 48
};

export function PeroLogo({ size = 'md', className, ...props }: PeroLogoProps) {
  const px = SIZE_MAP[size];

  return (
    <svg
      width={px}
      height={px}
      viewBox="0 0 32 32"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={clsx(className)}
      role="img"
      aria-label="Pero"
      {...props}
    >
      <rect
        x="2"
        y="2"
        width="28"
        height="28"
        rx="8"
        fill="var(--color-accent-primary-muted)"
        stroke="var(--color-accent-primary)"
        strokeWidth="1.5"
      />
      <path
        d="M9 23L13 19M23 9C19.5 9 15 11.5 13 15.5L11.5 20.5L16.5 19C20.5 17 23 12.5 23 9Z"
        stroke="var(--color-accent-primary)"
        strokeWidth="2"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      <path
        d="M15.5 13.5L18.5 16.5"
        stroke="var(--color-accent-primary)"
        strokeWidth="1.75"
        strokeLinecap="round"
      />
    </svg>
  );
}
