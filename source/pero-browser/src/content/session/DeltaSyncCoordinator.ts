import { ENGINE_LIMITS } from '../../shared/config/constants';
import type {
  IncrementalEdit,
  IncrementalSyncMode
} from '../../shared/contracts/engine.contracts';
import { computeTextEditWindow } from '../../shared/lib/text/diffShift';
import { computeFnv1a32 } from '../../shared/lib/text/fnv1a32';

export interface PreparedSyncPayload {
  readonly mode: IncrementalSyncMode;
  readonly baseVersion: number;
  readonly targetVersion: number;
  readonly fullText?: string;
  readonly edit?: IncrementalEdit;
  readonly expectedRawLength: number;
  readonly expectedFnv1a32: number;
}

/**
 * Pure client-side delta synchronization & sequence gate state machine.
 * Enforces the Golden Rule of Delta Sync: outgoing deltas are always computed relative
 * to the last backend-acknowledged text/version and monotonically sequenced so stale
 * in-flight Continue/Delta responses never corrupt acknowledged state.
 */
export class DeltaSyncCoordinator {
  private ackedVersion = 0;
  private ackedText = '';
  private hasServerSession = false;
  private sequence = 0;

  getAckedVersion(): number {
    return this.ackedVersion;
  }

  getAckedText(): string {
    return this.ackedText;
  }

  hasActiveSession(): boolean {
    return this.hasServerSession;
  }

  getSequence(): number {
    return this.sequence;
  }

  bumpSequence(): number {
    this.sequence += 1;
    return this.sequence;
  }

  isCurrentSequence(expectedSequence: number): boolean {
    return expectedSequence === this.sequence;
  }

  reset(): void {
    this.ackedVersion = 0;
    this.ackedText = '';
    this.hasServerSession = false;
  }

  prepareRequest(currentText: string, forceFull: boolean = false): PreparedSyncPayload {
    const hash32 = computeFnv1a32(currentText);

    if (!this.hasServerSession || forceFull || this.ackedVersion === 0) {
      return {
        mode: 'Full',
        baseVersion: this.ackedVersion,
        targetVersion: this.ackedVersion + 1,
        fullText: currentText,
        expectedRawLength: currentText.length,
        expectedFnv1a32: hash32
      };
    }

    if (currentText === this.ackedText) {
      return {
        mode: 'Recheck',
        baseVersion: this.ackedVersion,
        targetVersion: this.ackedVersion + 1,
        expectedRawLength: currentText.length,
        expectedFnv1a32: hash32
      };
    }

    const diff = computeTextEditWindow(this.ackedText, currentText);
    if (!diff) {
      return {
        mode: 'Recheck',
        baseVersion: this.ackedVersion,
        targetVersion: this.ackedVersion + 1,
        expectedRawLength: currentText.length,
        expectedFnv1a32: hash32
      };
    }

    const insertedText = currentText.slice(diff.start, diff.newEnd);
    const deleteLength = diff.oldEnd - diff.start;

    if (
      currentText.length > 256 &&
      insertedText.length > currentText.length * ENGINE_LIMITS.DeltaResyncMaxRatio
    ) {
      return {
        mode: 'Full',
        baseVersion: this.ackedVersion,
        targetVersion: this.ackedVersion + 1,
        fullText: currentText,
        expectedRawLength: currentText.length,
        expectedFnv1a32: hash32
      };
    }

    return {
      mode: 'Delta',
      baseVersion: this.ackedVersion,
      targetVersion: this.ackedVersion + 1,
      edit: {
        start: diff.start,
        deleteLength,
        insertedText
      },
      expectedRawLength: currentText.length,
      expectedFnv1a32: hash32
    };
  }

  prepareContinue(): PreparedSyncPayload | null {
    if (!this.hasServerSession || this.ackedVersion === 0) {
      return null;
    }

    return {
      mode: 'Continue',
      baseVersion: this.ackedVersion,
      targetVersion: this.ackedVersion,
      expectedRawLength: this.ackedText.length,
      expectedFnv1a32: computeFnv1a32(this.ackedText)
    };
  }

  acknowledgeResponse(
    sentTextSnapshot: string,
    appliedVersion: number,
    resyncRequired: boolean
  ): boolean {
    if (resyncRequired) {
      this.hasServerSession = false;
      return false;
    }

    this.hasServerSession = true;
    this.ackedVersion = appliedVersion;
    this.ackedText = sentTextSnapshot;
    return true;
  }
}
