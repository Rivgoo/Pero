import type { PresentedDiagnostic } from '../../shared/contracts/engine.contracts';
import type { ViewportRect } from './AncestorClipCalculator';

export interface MeasuredDiagnostic {
  readonly id: string;
  readonly diagnostic: PresentedDiagnostic;
  readonly rects: ReadonlyArray<ViewportRect>;
  readonly isZeroLength: boolean;
}

export function buildDiagnosticId(diagnostic: Pick<PresentedDiagnostic, 'span' | 'ruleId'>): string {
  return `${diagnostic.span.start}-${diagnostic.span.start + diagnostic.span.length}-${diagnostic.ruleId}`;
}

export class HitTestIndex {
  private items: ReadonlyArray<MeasuredDiagnostic> = [];
  private byId = new Map<string, MeasuredDiagnostic>();

  update(measured: ReadonlyArray<MeasuredDiagnostic>): void {
    this.items = measured;
    this.byId.clear();
    for (const item of measured) {
      this.byId.set(item.id, item);
    }
  }

  clear(): void {
    this.items = [];
    this.byId.clear();
  }

  getAll(): ReadonlyArray<MeasuredDiagnostic> {
    return this.items;
  }

  getById(id: string): MeasuredDiagnostic | undefined {
    return this.byId.get(id);
  }

  hitTestPoint(x: number, y: number, padX: number = 2, padY: number = 4): MeasuredDiagnostic | null {
    for (const item of this.items) {
      for (const rect of item.rects) {
        if (
          x >= rect.left - padX &&
          x <= rect.right + padX &&
          y >= rect.top - padY &&
          y <= rect.bottom + padY
        ) {
          return item;
        }
      }
    }
    return null;
  }

  findAtCaret(caretOffset: number): MeasuredDiagnostic | null {
    for (const item of this.items) {
      const start = item.diagnostic.span.start;
      const end = start + item.diagnostic.span.length;
      if (caretOffset >= start && caretOffset <= end) {
        return item;
      }
    }
    return null;
  }
}
