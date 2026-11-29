import type { PresentedDiagnostic, PresentedFix } from '../../shared/contracts/engine.contracts';
import type { EditableKind } from '../eligibility/FieldEligibilityClassifier';
import type { ViewportRect } from '../geometry/AncestorClipCalculator';
import type { MeasuredDiagnostic } from '../geometry/HitTestIndex';

export interface IEditableTargetAdapter {
  readonly element: HTMLElement;
  readonly kind: EditableKind;

  getText(): string;
  getCaretOffset(): number | null;
  isSelectionCollapsed(): boolean;
  setCaretOffset(offset: number): void;
  syncStyleMetrics(): void;
  measureDiagnostics(
    diagnostics: ReadonlyArray<PresentedDiagnostic>,
    clipRect: ViewportRect
  ): ReadonlyArray<MeasuredDiagnostic>;
  applyFix(diagnostic: PresentedDiagnostic, fix: PresentedFix): boolean;
  destroy(): void;
}
