import type { CSSProperties, HTMLAttributes, ReactNode, Ref } from 'react';
import { clsx } from 'clsx';
import { VisuallyHidden } from '../VisuallyHidden/VisuallyHidden';
import styles from './Skeleton.module.css';

export interface SkeletonRootProps extends HTMLAttributes<HTMLDivElement> {
  readonly children: ReactNode;
  readonly srMessage?: string;
}

export interface SkeletonShapeProps extends HTMLAttributes<HTMLDivElement> {
  readonly width?: number | string;
  readonly height?: number | string;
  readonly ref?: Ref<HTMLDivElement>;
}

function buildSizeStyle(
  width: number | string | undefined,
  height: number | string | undefined,
  style: CSSProperties | undefined
): CSSProperties {
  return {
    ...(width !== undefined ? { width: typeof width === 'number' ? `${width}px` : width } : {}),
    ...(height !== undefined ? { height: typeof height === 'number' ? `${height}px` : height } : {}),
    ...style
  };
}

export const Skeleton = {
  Root({ children, srMessage = 'Завантаження…', ...props }: SkeletonRootProps) {
    return (
      <div className={styles.root} aria-busy="true" aria-live="polite" {...props}>
        <VisuallyHidden>{srMessage}</VisuallyHidden>
        <div aria-hidden="true" style={{ display: 'contents' }}>
          {children}
        </div>
      </div>
    );
  },

  Line({ className, style, width, height, ref, ...props }: SkeletonShapeProps) {
    return (
      <div
        ref={ref}
        className={clsx(styles.shape, styles.shimmer, styles.line, className)}
        style={buildSizeStyle(width, height, style)}
        {...props}
      />
    );
  },

  Rect({ className, style, width, height, ref, ...props }: SkeletonShapeProps) {
    return (
      <div
        ref={ref}
        className={clsx(styles.shape, styles.shimmer, styles.rect, className)}
        style={buildSizeStyle(width, height, style)}
        {...props}
      />
    );
  },

  Circle({ className, style, width, height, ref, ...props }: SkeletonShapeProps) {
    return (
      <div
        ref={ref}
        className={clsx(styles.shape, styles.shimmer, styles.circle, className)}
        style={buildSizeStyle(width, height, style)}
        {...props}
      />
    );
  }
};
