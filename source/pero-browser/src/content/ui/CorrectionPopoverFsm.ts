import type { ViewportRect } from '../geometry/AncestorClipCalculator';

export type PopoverFsmState =
  | 'HIDDEN'
  | 'HOVER_ARMING'
  | 'OPEN_HOVER'
  | 'OPEN_PINNED_CLICK'
  | 'OPEN_KEYBOARD'
  | 'APPLYING_FIX';

export interface PopoverFsmSnapshot {
  readonly state: PopoverFsmState;
  readonly diagnosticId: string | null;
  readonly infoExpanded: boolean;
}

export const POPOVER_TIMINGS = {
  HoverArmDelayMs: 220,
  FastSwitchDelayMs: 110,
  LeaveGraceMs: 240
} as const;

export function isPointInSafeHoverCorridor(
  x: number,
  y: number,
  anchorRect: ViewportRect,
  popoverRect: ViewportRect,
  padPx: number = 16
): boolean {
  const minX = Math.min(anchorRect.left, popoverRect.left) - padPx;
  const maxX = Math.max(anchorRect.right, popoverRect.right) + padPx;
  const minY = Math.min(anchorRect.top, popoverRect.top) - padPx;
  const maxY = Math.max(anchorRect.bottom, popoverRect.bottom) + padPx;
  return x >= minX && x <= maxX && y >= minY && y <= maxY;
}

export class CorrectionPopoverFsm {
  private state: PopoverFsmState = 'HIDDEN';
  private diagnosticId: string | null = null;
  private infoExpanded = false;

  getSnapshot(): PopoverFsmSnapshot {
    return {
      state: this.state,
      diagnosticId: this.diagnosticId,
      infoExpanded: this.infoExpanded
    };
  }

  isOpen(): boolean {
    return (
      this.state === 'OPEN_HOVER' ||
      this.state === 'OPEN_PINNED_CLICK' ||
      this.state === 'OPEN_KEYBOARD'
    );
  }

  hoverEnterUnderline(diagnosticId: string): {
    readonly action: 'none' | 'arm' | 'open-immediate';
    readonly delayMs: number;
  } {
    if (this.state === 'APPLYING_FIX') {
      return { action: 'none', delayMs: 0 };
    }

    if (this.diagnosticId === diagnosticId && this.isOpen()) {
      return { action: 'none', delayMs: 0 };
    }

    if (this.state === 'HOVER_ARMING' && this.diagnosticId === diagnosticId) {
      return { action: 'none', delayMs: 0 };
    }

    const wasAlreadyOpen = this.isOpen();
    this.diagnosticId = diagnosticId;
    this.infoExpanded = false;
    this.state = 'HOVER_ARMING';

    return {
      action: 'arm',
      delayMs: wasAlreadyOpen ? POPOVER_TIMINGS.FastSwitchDelayMs : POPOVER_TIMINGS.HoverArmDelayMs
    };
  }

  hoverArmElapsed(): boolean {
    if (this.state !== 'HOVER_ARMING' || !this.diagnosticId) {
      return false;
    }
    this.state = 'OPEN_HOVER';
    return true;
  }

  hoverLeaveToVoid(): 'cancel-arm' | 'schedule-close' | 'none' {
    if (this.state === 'HOVER_ARMING') {
      this.reset();
      return 'cancel-arm';
    }
    if (this.state === 'OPEN_HOVER') {
      return 'schedule-close';
    }
    return 'none';
  }

  hoverGraceExpired(): boolean {
    if (this.state !== 'OPEN_HOVER') {
      return false;
    }
    this.reset();
    return true;
  }

  /**
   * Returns true if the card was already visibly open for the same diagnostic
   * (allowing the caller to pin it in place without flickering or rebuilding DOM).
   */
  clickOpen(diagnosticId: string): boolean {
    const alreadyOpenSame = this.diagnosticId === diagnosticId && this.isOpen();
    this.diagnosticId = diagnosticId;
    if (!alreadyOpenSame) {
      this.infoExpanded = false;
    }
    this.state = 'OPEN_PINNED_CLICK';
    return alreadyOpenSame;
  }

  keyboardOpen(diagnosticId: string): void {
    this.diagnosticId = diagnosticId;
    this.infoExpanded = false;
    this.state = 'OPEN_KEYBOARD';
  }

  toggleInfoExpanded(): boolean {
    if (!this.isOpen()) return false;
    this.infoExpanded = !this.infoExpanded;
    if (this.state === 'OPEN_HOVER') {
      this.state = 'OPEN_PINNED_CLICK';
    }
    return this.infoExpanded;
  }

  beginApplyingFix(): void {
    this.state = 'APPLYING_FIX';
  }

  finishApplyingFix(): void {
    this.reset();
  }

  dismiss(): void {
    this.reset();
  }

  private reset(): void {
    this.state = 'HIDDEN';
    this.diagnosticId = null;
    this.infoExpanded = false;
  }
}
