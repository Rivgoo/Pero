import { describe, expect, it } from 'vitest';
import {
  compositeOver,
  computeContrastRatio,
  computeRelativeLuminance,
  parseCssColor
} from './luminance';

describe('color luminance utilities', () => {
  it('parses rgb, rgba, modern space-separated rgb, hex, and transparent values', () => {
    expect(parseCssColor('rgb(255, 128, 0)')).toEqual({ r: 255, g: 128, b: 0, a: 1 });
    expect(parseCssColor('rgba(18, 14, 10, 0.5)')).toEqual({ r: 18, g: 14, b: 10, a: 0.5 });
    expect(parseCssColor('rgb(18 14 10 / 50%)')).toEqual({ r: 18, g: 14, b: 10, a: 0.5 });
    expect(parseCssColor('#FAF8F5')).toEqual({ r: 250, g: 248, b: 245, a: 1 });
    expect(parseCssColor('#000')).toEqual({ r: 0, g: 0, b: 0, a: 1 });
    expect(parseCssColor('transparent')).toEqual({ r: 0, g: 0, b: 0, a: 0 });
    expect(parseCssColor('invalid')).toBeNull();
  });

  it('computes WCAG 2.1 relative luminance and contrast ratios accurately', () => {
    const black = { r: 0, g: 0, b: 0 };
    const white = { r: 255, g: 255, b: 255 };
    expect(computeRelativeLuminance(black)).toBeCloseTo(0, 5);
    expect(computeRelativeLuminance(white)).toBeCloseTo(1, 5);
    expect(computeContrastRatio(black, white)).toBeCloseTo(21, 2);
  });

  it('composites translucent layers over opaque backgrounds correctly', () => {
    const blended = compositeOver({ r: 0, g: 0, b: 0, a: 0.5 }, { r: 255, g: 255, b: 255, a: 1 });
    expect(blended.r).toBeCloseTo(127.5, 1);
    expect(blended.g).toBeCloseTo(127.5, 1);
    expect(blended.b).toBeCloseTo(127.5, 1);
    expect(blended.a).toBeCloseTo(1, 5);
  });
});
