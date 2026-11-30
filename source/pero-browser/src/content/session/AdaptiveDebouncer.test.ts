import { describe, expect, it } from 'vitest';
import { computeAdaptiveDelayMs, isSentenceBoundaryInput } from './AdaptiveDebouncer';

describe('AdaptiveDebouncer', () => {
  it('keeps low-latency incremental debounce across document sizes and triggers fast on paste/terminators', () => {
    expect(computeAdaptiveDelayMs(120, false)).toBe(240);
    expect(computeAdaptiveDelayMs(3000, false)).toBe(240);
    expect(computeAdaptiveDelayMs(12000, false)).toBe(280);
    expect(computeAdaptiveDelayMs(5000, true)).toBe(140);

    expect(isSentenceBoundaryInput('.', 'insertText')).toBe(true);
    expect(isSentenceBoundaryInput(null, 'insertFromPaste')).toBe(true);
    expect(isSentenceBoundaryInput('а', 'insertText')).toBe(false);
  });
});
