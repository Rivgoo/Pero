import { describe, expect, it } from 'vitest';
import {
  computeClipPathInset,
  intersectRects,
  isRectVisibleInClip,
  makeViewportRect
} from './AncestorClipCalculator';

describe('AncestorClipCalculator', () => {
  it('computes exact intersection rectangles and handles disjoint bounds', () => {
    const a = makeViewportRect(10, 20, 200, 150);
    const b = makeViewportRect(50, 40, 300, 80);
    expect(intersectRects(a, b)).toEqual({
      left: 50,
      top: 40,
      right: 210,
      bottom: 120,
      width: 160,
      height: 80
    });

    const disjoint = makeViewportRect(500, 500, 100, 100);
    expect(intersectRects(a, disjoint).width).toBe(0);
    expect(isRectVisibleInClip(disjoint, a)).toBe(false);
  });

  it('produces valid CSS clip-path inset values clamped to viewport boundaries', () => {
    const clip = makeViewportRect(100, 50, 400, 300);
    expect(computeClipPathInset(clip, 1000, 800)).toBe('inset(50.0px 500.0px 450.0px 100.0px)');
  });
});
