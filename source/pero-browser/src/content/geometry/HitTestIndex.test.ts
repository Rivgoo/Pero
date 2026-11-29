import { describe, expect, it } from 'vitest';
import type { PresentedDiagnostic } from '../../shared/contracts/engine.contracts';
import { makeViewportRect } from './AncestorClipCalculator';
import { buildDiagnosticId, HitTestIndex } from './HitTestIndex';

function fakeDiagnostic(start: number, length: number, ruleId: string): PresentedDiagnostic {
  return {
    ruleId,
    category: 'Spelling',
    severity: 'Error',
    span: { start, length },
    originalText: 'x'.repeat(length),
    fixes: [],
    confidence: 1,
    title: 'T',
    description: 'D',
    channel: 'spelling',
    underlineVariant: 'wavy',
    hydratedFixes: []
  };
}

describe('HitTestIndex', () => {
  it('resolves pointer coordinates with forgiving padding and caret offsets', () => {
    const index = new HitTestIndex();
    const d1 = fakeDiagnostic(0, 5, 'UK_UA_SPELLING_ERROR');
    const id1 = buildDiagnosticId(d1);

    index.update([
      {
        id: id1,
        diagnostic: d1,
        rects: [makeViewportRect(100, 200, 48, 18)],
        isZeroLength: false
      }
    ]);

    expect(index.hitTestPoint(120, 220)?.id).toBe(id1);
    expect(index.hitTestPoint(120, 221)?.id).toBe(id1);
    expect(index.hitTestPoint(50, 50)).toBeNull();

    expect(index.findAtCaret(3)?.id).toBe(id1);
    expect(index.findAtCaret(9)).toBeNull();
  });
});
