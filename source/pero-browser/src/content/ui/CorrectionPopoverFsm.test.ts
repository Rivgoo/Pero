import { describe, expect, it } from 'vitest';
import { makeViewportRect } from '../geometry/AncestorClipCalculator';
import {
  CorrectionPopoverFsm,
  isPointInSafeHoverCorridor,
  POPOVER_TIMINGS
} from './CorrectionPopoverFsm';

describe('CorrectionPopoverFsm', () => {
  it('arms hover, fast-switches across adjacent errors, avoids re-arming same id, and honors grace close', () => {
    const fsm = new CorrectionPopoverFsm();

    const firstArm = fsm.hoverEnterUnderline('0-5-ERR');
    expect(firstArm).toEqual({ action: 'arm', delayMs: POPOVER_TIMINGS.HoverArmDelayMs });
    expect(fsm.hoverEnterUnderline('0-5-ERR').action).toBe('none');
    expect(fsm.getSnapshot().state).toBe('HOVER_ARMING');

    expect(fsm.hoverArmElapsed()).toBe(true);
    expect(fsm.getSnapshot().state).toBe('OPEN_HOVER');

    // Clicking the already-hovered word pins without re-rendering
    expect(fsm.clickOpen('0-5-ERR')).toBe(true);
    expect(fsm.getSnapshot().state).toBe('OPEN_PINNED_CLICK');

    // Moving to a second error while already open uses fast switch
    const secondArm = fsm.hoverEnterUnderline('10-15-ERR');
    expect(secondArm).toEqual({ action: 'arm', delayMs: POPOVER_TIMINGS.FastSwitchDelayMs });
    expect(fsm.hoverArmElapsed()).toBe(true);
    expect(fsm.getSnapshot().diagnosticId).toBe('10-15-ERR');

    expect(fsm.hoverLeaveToVoid()).toBe('schedule-close');
    expect(fsm.hoverGraceExpired()).toBe(true);
    expect(fsm.getSnapshot().state).toBe('HIDDEN');
  });

  it('pins OPEN_HOVER to OPEN_PINNED_CLICK when expanding info drawer so hover leave never closes it', () => {
    const fsm = new CorrectionPopoverFsm();
    fsm.hoverEnterUnderline('0-5-ERR');
    fsm.hoverArmElapsed();

    expect(fsm.toggleInfoExpanded()).toBe(true);
    expect(fsm.getSnapshot().state).toBe('OPEN_PINNED_CLICK');
    expect(fsm.hoverLeaveToVoid()).toBe('none');
    expect(fsm.hoverGraceExpired()).toBe(false);
  });

  it('supports keyboard takeover, apply-fix locking, and safe hover corridor geometry', () => {
    const fsm = new CorrectionPopoverFsm();
    fsm.keyboardOpen('0-5-ERR');
    expect(fsm.getSnapshot().state).toBe('OPEN_KEYBOARD');

    fsm.beginApplyingFix();
    expect(fsm.hoverEnterUnderline('9-12-ERR').action).toBe('none');
    fsm.finishApplyingFix();
    expect(fsm.isOpen()).toBe(false);

    const anchor = makeViewportRect(100, 200, 60, 18);
    const popover = makeViewportRect(100, 224, 260, 80);
    // Point in the vertical gap between underline bottom (y=218) and popover top (y=224)
    expect(isPointInSafeHoverCorridor(130, 221, anchor, popover)).toBe(true);
    expect(isPointInSafeHoverCorridor(500, 500, anchor, popover)).toBe(false);
  });
});
