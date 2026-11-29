import { describe, expect, it } from 'vitest';
import {
  applyEditsToText,
  buildAtomicReplacement,
  matchesDiagnosticOriginal
} from './editApplier';

describe('shared editApplier', () => {
  it('verifies exact raw slice anchoring and detects offset drift', () => {
    expect(
      matchesDiagnosticOriginal('Привіт , світ!', {
        span: { start: 6, length: 2 },
        originalText: ' ,'
      })
    ).toBe(true);

    expect(
      matchesDiagnosticOriginal('Привіт, світ!', {
        span: { start: 6, length: 2 },
        originalText: ' ,'
      })
    ).toBe(false);
  });

  it('applies Replace, zero-length Insert, Delete, and back-to-front multi-edit fixes', () => {
    const replaced = applyEditsToText('Це првит.', [
      { span: { start: 3, length: 5 }, replacementText: 'привіт' }
    ]);
    expect(replaced.ok).toBe(true);
    expect(replaced.text).toBe('Це привіт.');

    const multi = applyEditsToText('« слово »', [
      { span: { start: 1, length: 1 }, replacementText: '' },
      { span: { start: 7, length: 1 }, replacementText: '' }
    ]);
    expect(multi.ok).toBe(true);
    expect(multi.text).toBe('«слово»');
  });

  it('collapses multi-edit fixes into one atomic bounding replacement for single-step Undo', () => {
    const atomic = buildAtomicReplacement('Текст « слово » тут', [
      { span: { start: 7, length: 1 }, replacementText: '' },
      { span: { start: 13, length: 1 }, replacementText: '' }
    ]);

    expect(atomic.ok).toBe(true);
    expect(atomic.span).toEqual({ start: 7, length: 7 });
    expect(atomic.replacementText).toBe('слово');
    expect(atomic.nextFullText).toBe('Текст «слово» тут');
    expect(atomic.caretAfterEdit).toBe(12);
  });

  it('rejects invalid, empty, or overlapping edits cleanly', () => {
    expect(buildAtomicReplacement('текст', []).ok).toBe(false);
    expect(
      buildAtomicReplacement('текст', [
        { span: { start: 1, length: 3 }, replacementText: 'a' },
        { span: { start: 2, length: 2 }, replacementText: 'b' }
      ]).ok
    ).toBe(false);
  });
});
