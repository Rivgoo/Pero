import { describe, expect, it } from 'vitest';
import { applyEditsToText, matchesDiagnosticOriginal } from './editApplier';

describe('editApplier', () => {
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

    expect(
      matchesDiagnosticOriginal('абв', {
        span: { start: 2, length: 5 },
        originalText: 'в'
      })
    ).toBe(false);
  });

  it('applies Replace, zero-length Insert, and Delete edits cleanly', () => {
    const replaced = applyEditsToText('Це првит.', [
      { span: { start: 3, length: 5 }, replacementText: 'привіт' }
    ]);
    expect(replaced.ok).toBe(true);
    expect(replaced.text).toBe('Це привіт.');

    const inserted = applyEditsToText('Привіт,світ!', [
      { span: { start: 7, length: 0 }, replacementText: ' ' }
    ]);
    expect(inserted.ok).toBe(true);
    expect(inserted.text).toBe('Привіт, світ!');

    const deleted = applyEditsToText('Привіт (світ', [
      { span: { start: 7, length: 1 }, replacementText: '' }
    ]);
    expect(deleted.ok).toBe(true);
    expect(deleted.text).toBe('Привіт світ');
  });

  it('sorts multi-edit fixes back-to-front so earlier offsets stay valid', () => {
    const result = applyEditsToText('« слово »', [
      { span: { start: 1, length: 1 }, replacementText: '' },
      { span: { start: 7, length: 1 }, replacementText: '' }
    ]);

    expect(result.ok).toBe(true);
    expect(result.text).toBe('«слово»');
  });

  it('rejects empty edits, overlapping edits, and out-of-bounds spans without corrupting text', () => {
    expect(applyEditsToText('текст', []).ok).toBe(false);
    expect(
      applyEditsToText('текст', [{ span: { start: 3, length: 5 }, replacementText: 'x' }]).ok
    ).toBe(false);
    expect(
      applyEditsToText('текст', [
        { span: { start: 1, length: 3 }, replacementText: 'a' },
        { span: { start: 2, length: 2 }, replacementText: 'b' }
      ]).ok
    ).toBe(false);
  });
});
