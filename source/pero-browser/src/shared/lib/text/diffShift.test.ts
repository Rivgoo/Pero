import { describe, expect, it } from 'vitest';
import type { PresentedDiagnostic } from '../../contracts/engine.contracts';
import { computeTextEditWindow, shiftDiagnosticsAfterEdit } from './diffShift';

function makeDiag(start: number, originalText: string, replacement: string): PresentedDiagnostic {
  const span = { start, length: originalText.length };
  const fix = {
    kind: 'Replace' as const,
    edits: [{ span, replacementText: replacement }],
    confidence: 0.9,
    label: replacement,
    tone: 'primary' as const,
    iconHint: 'none' as const
  };

  return {
    ruleId: 'UK_UA_SPELLING_ERROR',
    category: 'Spelling',
    severity: 'Error',
    span,
    originalText,
    fixes: [fix],
    confidence: 0.9,
    title: 'Орфографічна помилка',
    description: 'Опис',
    channel: 'spelling',
    underlineVariant: 'wavy',
    hydratedFixes: [fix]
  };
}

describe('diffShift optimistic offset preservation', () => {
  it('computes exact prefix/suffix diff window for insert, delete, and replace edits', () => {
    expect(computeTextEditWindow('Привіт світ', 'Привіт світ')).toBeNull();
    expect(computeTextEditWindow('Привіт світ', 'Привіт, світ')).toEqual({
      start: 6,
      oldEnd: 6,
      newEnd: 7,
      delta: 1
    });
    expect(computeTextEditWindow('Привіт, світ', 'Привіт світ')).toEqual({
      start: 6,
      oldEnd: 7,
      newEnd: 6,
      delta: -1
    });
  });

  it('preserves untouched upstream diagnostics, invalidates edited ones, and shifts downstream spans', () => {
    const prev = 'Првит! Це текст з помлкою у кінці.';
    const d1 = makeDiag(0, 'Првит', 'Привіт');
    const d2 = makeDiag(18, 'помлкою', 'помилкою');

    // Insert "новий " before "текст" (index 10)
    const next = 'Првит! Це новий текст з помлкою у кінці.';
    const shifted = shiftDiagnosticsAfterEdit(prev, next, [d1, d2]);

    expect(shifted).toHaveLength(2);
    expect(shifted[0]?.span).toEqual({ start: 0, length: 5 });
    expect(shifted[1]?.span).toEqual({ start: 24, length: 7 });
    expect(shifted[1]?.hydratedFixes[0]?.edits[0]?.span).toEqual({ start: 24, length: 7 });
    expect(next.slice(24, 31)).toBe('помлкою');

    // Editing directly inside d1 invalidates d1 while shifting d2 cleanly
    const fixedFirst = 'Привіт! Це текст з помлкою у кінці.';
    const afterFixingFirst = shiftDiagnosticsAfterEdit(prev, fixedFirst, [d1, d2]);
    expect(afterFixingFirst).toHaveLength(1);
    expect(afterFixingFirst[0]?.originalText).toBe('помлкою');
    expect(afterFixingFirst[0]?.span).toEqual({ start: 19, length: 7 });
  });
});
