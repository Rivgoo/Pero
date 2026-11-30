import { describe, expect, it } from 'vitest';
import { computeFnv1a32 } from '../../shared/lib/text/fnv1a32';
import { DeltaSyncCoordinator } from './DeltaSyncCoordinator';

describe('DeltaSyncCoordinator', () => {
  it('transitions from cold Full to Delta/Recheck/Continue and recovers cleanly on resyncRequired', () => {
    const sync = new DeltaSyncCoordinator();

    // 1. Cold start sends Full
    const t1 = 'Перший абзац.\n\nДругий абзац.';
    const req1 = sync.prepareRequest(t1);
    expect(req1.mode).toBe('Full');
    expect(req1.targetVersion).toBe(1);
    expect(req1.fullText).toBe(t1);
    expect(req1.expectedFnv1a32).toBe(computeFnv1a32(t1));

    // Suppose progressive response returns appliedVersion=1, isComplete=false
    expect(sync.acknowledgeResponse(t1, 1, false)).toBe(true);
    expect(sync.getAckedText()).toBe(t1);
    const cont = sync.prepareContinue();
    expect(cont?.mode).toBe('Continue');
    expect(cont?.baseVersion).toBe(1);

    // 2. Concurrent edits before acknowledgment both anchor to lastAckedText (t1)
    const t2a = 'Перший оновлений абзац.\n\nДругий абзац.';
    const req2a = sync.prepareRequest(t2a);
    expect(req2a.mode).toBe('Delta');
    expect(req2a.baseVersion).toBe(1);
    expect(req2a.edit).toEqual({ start: 7, deleteLength: 0, insertedText: 'оновлений ' });

    // Suppose req2a was superseded/never acked, and user typed another word
    const t2b = 'Перший оновлений великий абзац.\n\nДругий абзац.';
    const req2b = sync.prepareRequest(t2b);
    expect(req2b.mode).toBe('Delta');
    expect(req2b.baseVersion).toBe(1);
    expect(req2b.edit).toEqual({ start: 7, deleteLength: 0, insertedText: 'оновлений великий ' });

    expect(sync.acknowledgeResponse(t2b, 2, false)).toBe(true);

    // 3. Unchanged text sends Recheck
    const recheck = sync.prepareRequest(t2b);
    expect(recheck.mode).toBe('Recheck');
    expect(recheck.baseVersion).toBe(2);

    // 4. Offscreen sleep/restart triggers resyncRequired -> falls back to Full
    expect(sync.acknowledgeResponse(t2b, 0, true)).toBe(false);
    expect(sync.hasActiveSession()).toBe(false);
    const recovered = sync.prepareRequest(t2b);
    expect(recovered.mode).toBe('Full');
    expect(recovered.fullText).toBe(t2b);
  });

  it('invalidates in-flight Continue sequences monotonically on local edits and resets', () => {
    const sync = new DeltaSyncCoordinator();
    const seq1 = sync.bumpSequence();
    expect(sync.isCurrentSequence(seq1)).toBe(true);

    sync.acknowledgeResponse('Початковий текст.', 1, false);
    const snapshotForContinue = sync.getAckedText();
    expect(snapshotForContinue).toBe('Початковий текст.');

    // User types before in-flight Continue returns -> bumpSequence invalidates seq1
    const seq2 = sync.bumpSequence();
    expect(seq2).toBeGreaterThan(seq1);
    expect(sync.isCurrentSequence(seq1)).toBe(false);
    expect(sync.isCurrentSequence(seq2)).toBe(true);

    // Reset keeps sequence strictly monotonic so pre-reset responses remain rejected
    sync.reset();
    expect(sync.getAckedText()).toBe('');
    expect(sync.hasActiveSession()).toBe(false);
    expect(sync.getSequence()).toBe(seq2);
    expect(sync.isCurrentSequence(seq1)).toBe(false);
  });
});
