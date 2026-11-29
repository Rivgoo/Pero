import { describe, expect, it } from 'vitest';
import { computeAdaptiveDelayMs, isSentenceBoundaryInput } from './AdaptiveDebouncer';

describe('AdaptiveDebouncer', () => {
  it('scales debounce delay gracefully by document length and triggers fast on paste/terminators', () => {
    expect(computeAdaptiveDelayMs(120, false)).toBe(320);
    expect(computeAdaptiveDelayMs(3000, false)).toBe(500);
    expect(computeAdaptiveDelayMs(12000, false)).toBe(700);
    expect(computeAdaptiveDelayMs(5000, true)).toBe(140);

    expect(isSentenceBoundaryInput('.', 'insertText')).toBe(true);
    expect(isSentenceBoundaryInput(null, 'insertFromPaste')).toBe(true);
    expect(isSentenceBoundaryInput('а', 'insertText')).toBe(false);
  });
});
