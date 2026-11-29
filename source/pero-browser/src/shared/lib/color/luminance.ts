import type { ResolvedTheme } from '../../contracts/storage.contracts';

export interface RgbaColor {
  readonly r: number;
  readonly g: number;
  readonly b: number;
  readonly a: number;
}

const WHITE_FALLBACK: RgbaColor = { r: 255, g: 255, b: 255, a: 1 };
const DARK_SURFACE_THRESHOLD = 0.35;

export function parseCssColor(raw: string | null | undefined): RgbaColor | null {
  if (!raw) return null;
  const trimmed = raw.trim().toLowerCase();

  if (trimmed === 'transparent') {
    return { r: 0, g: 0, b: 0, a: 0 };
  }

  const rgbMatch =
    /^rgba?\(\s*([\d.]+)\s*[,\s]\s*([\d.]+)\s*[,\s]\s*([\d.]+)(?:\s*[,/]\s*([\d.]+%?))?\s*\)$/.exec(
      trimmed
    );
  if (rgbMatch) {
    const r = clampByte(Number(rgbMatch[1]));
    const g = clampByte(Number(rgbMatch[2]));
    const b = clampByte(Number(rgbMatch[3]));
    const rawAlpha = rgbMatch[4];
    let a = 1;
    if (rawAlpha !== undefined) {
      a = rawAlpha.endsWith('%') ? Number(rawAlpha.slice(0, -1)) / 100 : Number(rawAlpha);
    }
    return { r, g, b, a: clampUnit(a) };
  }

  const hexMatch = /^#([0-9a-f]{3}|[0-9a-f]{4}|[0-9a-f]{6}|[0-9a-f]{8})$/.exec(trimmed);
  if (hexMatch && hexMatch[1]) {
    const hex = hexMatch[1];
    if (hex.length === 3 || hex.length === 4) {
      const r = parseInt((hex[0] ?? '0') + (hex[0] ?? '0'), 16);
      const g = parseInt((hex[1] ?? '0') + (hex[1] ?? '0'), 16);
      const b = parseInt((hex[2] ?? '0') + (hex[2] ?? '0'), 16);
      const a = hex.length === 4 ? parseInt((hex[3] ?? 'f') + (hex[3] ?? 'f'), 16) / 255 : 1;
      return { r, g, b, a: clampUnit(a) };
    }
    const r = parseInt(hex.slice(0, 2), 16);
    const g = parseInt(hex.slice(2, 4), 16);
    const b = parseInt(hex.slice(4, 6), 16);
    const a = hex.length === 8 ? parseInt(hex.slice(6, 8), 16) / 255 : 1;
    return { r, g, b, a: clampUnit(a) };
  }

  return null;
}

export function compositeOver(foreground: RgbaColor, background: RgbaColor): RgbaColor {
  const alphaOut = foreground.a + background.a * (1 - foreground.a);
  if (alphaOut <= 0) {
    return { r: 0, g: 0, b: 0, a: 0 };
  }

  const r = (foreground.r * foreground.a + background.r * background.a * (1 - foreground.a)) / alphaOut;
  const g = (foreground.g * foreground.a + background.g * background.a * (1 - foreground.a)) / alphaOut;
  const b = (foreground.b * foreground.a + background.b * background.a * (1 - foreground.a)) / alphaOut;

  return { r, g, b, a: alphaOut };
}

function srgbChannelToLinear(byteChannel: number): number {
  const srgb = clampByte(byteChannel) / 255;
  return srgb <= 0.04045 ? srgb / 12.92 : Math.pow((srgb + 0.055) / 1.055, 2.4);
}

export function computeRelativeLuminance(color: Pick<RgbaColor, 'r' | 'g' | 'b'>): number {
  const rLin = srgbChannelToLinear(color.r);
  const gLin = srgbChannelToLinear(color.g);
  const bLin = srgbChannelToLinear(color.b);
  return 0.2126 * rLin + 0.7152 * gLin + 0.0722 * bLin;
}

export function computeContrastRatio(
  first: Pick<RgbaColor, 'r' | 'g' | 'b'>,
  second: Pick<RgbaColor, 'r' | 'g' | 'b'>
): number {
  const l1 = computeRelativeLuminance(first);
  const l2 = computeRelativeLuminance(second);
  const lighter = Math.max(l1, l2);
  const darker = Math.min(l1, l2);
  return (lighter + 0.05) / (darker + 0.05);
}

export function resolveEffectiveBackgroundColor(element: Element): {
  readonly color: RgbaColor;
  readonly hasOpaqueOrTintedLayer: boolean;
} {
  const layers: RgbaColor[] = [];
  let current: Element | null = element;

  while (current) {
    const bgRaw = window.getComputedStyle(current).backgroundColor;
    const parsed = parseCssColor(bgRaw);
    if (parsed && parsed.a > 0.05) {
      layers.push(parsed);
      if (parsed.a >= 0.99) {
        break;
      }
    }
    current = current.parentElement;
  }

  let composite = WHITE_FALLBACK;
  for (let i = layers.length - 1; i >= 0; i--) {
    const layer = layers[i];
    if (layer) {
      composite = compositeOver(layer, composite);
    }
  }

  return {
    color: composite,
    hasOpaqueOrTintedLayer: layers.length > 0
  };
}

export function detectElementSurfaceTheme(element: Element): ResolvedTheme {
  const { color, hasOpaqueOrTintedLayer } = resolveEffectiveBackgroundColor(element);
  if (hasOpaqueOrTintedLayer) {
    return computeRelativeLuminance(color) < DARK_SURFACE_THRESHOLD ? 'dark' : 'light';
  }

  // Fallback when all ancestors report transparent backgrounds: infer from foreground text color
  const fgColor = parseCssColor(window.getComputedStyle(element).color);
  if (fgColor && fgColor.a > 0.3) {
    return computeRelativeLuminance(fgColor) > 0.45 ? 'dark' : 'light';
  }

  const rootScheme = window.getComputedStyle(document.documentElement).colorScheme;
  if (rootScheme === 'dark') {
    return 'dark';
  }

  return 'light';
}

function clampByte(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.max(0, Math.min(255, value));
}

function clampUnit(value: number): number {
  if (!Number.isFinite(value)) return 1;
  return Math.max(0, Math.min(1, value));
}
