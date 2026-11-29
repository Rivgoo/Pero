export interface ViewportRect {
  readonly left: number;
  readonly top: number;
  readonly right: number;
  readonly bottom: number;
  readonly width: number;
  readonly height: number;
}

const CLIPPING_OVERFLOW_VALUES = new Set(['hidden', 'clip', 'scroll', 'auto']);

export function makeViewportRect(
  left: number,
  top: number,
  width: number,
  height: number
): ViewportRect {
  const safeW = Math.max(0, width);
  const safeH = Math.max(0, height);
  return {
    left,
    top,
    right: left + safeW,
    bottom: top + safeH,
    width: safeW,
    height: safeH
  };
}

export function intersectRects(a: ViewportRect, b: ViewportRect): ViewportRect {
  const left = Math.max(a.left, b.left);
  const top = Math.max(a.top, b.top);
  const right = Math.min(a.right, b.right);
  const bottom = Math.min(a.bottom, b.bottom);
  return makeViewportRect(left, top, right - left, bottom - top);
}

export function isRectVisibleInClip(rect: ViewportRect, clip: ViewportRect): boolean {
  if (clip.width <= 0 || clip.height <= 0) return false;
  return (
    rect.right > clip.left &&
    rect.left < clip.right &&
    rect.bottom > clip.top &&
    rect.top < clip.bottom
  );
}

export function computeClipPathInset(
  clip: ViewportRect,
  viewportWidth: number,
  viewportHeight: number
): string {
  const top = Math.max(0, clip.top);
  const left = Math.max(0, clip.left);
  const right = Math.max(0, viewportWidth - clip.right);
  const bottom = Math.max(0, viewportHeight - clip.bottom);
  return `inset(${top.toFixed(1)}px ${right.toFixed(1)}px ${bottom.toFixed(1)}px ${left.toFixed(1)}px)`;
}

export function computeAncestorClipRect(element: HTMLElement): ViewportRect {
  const targetRect = element.getBoundingClientRect();
  const targetComputed = window.getComputedStyle(element);
  const borderL = Number.parseFloat(targetComputed.borderLeftWidth) || 0;
  const borderT = Number.parseFloat(targetComputed.borderTopWidth) || 0;

  let clip = makeViewportRect(
    targetRect.left + borderL,
    targetRect.top + borderT,
    element.clientWidth > 0 ? element.clientWidth : targetRect.width,
    element.clientHeight > 0 ? element.clientHeight : targetRect.height
  );

  let parent = element.parentElement;
  while (parent && parent !== document.documentElement) {
    const style = window.getComputedStyle(parent);
    if (
      CLIPPING_OVERFLOW_VALUES.has(style.overflowX) ||
      CLIPPING_OVERFLOW_VALUES.has(style.overflowY)
    ) {
      const pRect = parent.getBoundingClientRect();
      const pBorderL = Number.parseFloat(style.borderLeftWidth) || 0;
      const pBorderT = Number.parseFloat(style.borderTopWidth) || 0;
      const ancestorClient = makeViewportRect(
        pRect.left + pBorderL,
        pRect.top + pBorderT,
        parent.clientWidth > 0 ? parent.clientWidth : pRect.width,
        parent.clientHeight > 0 ? parent.clientHeight : pRect.height
      );
      clip = intersectRects(clip, ancestorClient);
      if (clip.width <= 0 || clip.height <= 0) {
        return clip;
      }
    }
    parent = parent.parentElement;
  }

  const viewportRect = makeViewportRect(0, 0, window.innerWidth, window.innerHeight);
  return intersectRects(clip, viewportRect);
}
