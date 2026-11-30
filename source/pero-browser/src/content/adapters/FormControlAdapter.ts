import type { PresentedDiagnostic, PresentedFix } from '../../shared/contracts/engine.contracts';
import {
  buildAtomicReplacement,
  matchesDiagnosticOriginal
} from '../../shared/lib/text/editApplier';
import {
  isRectVisibleInClip,
  makeViewportRect,
  type ViewportRect
} from '../geometry/AncestorClipCalculator';
import { buildDiagnosticId, type MeasuredDiagnostic } from '../geometry/HitTestIndex';
import type { IEditableTargetAdapter, VisibleTextRange } from './IEditableTargetAdapter';

const MIRRORED_STYLE_PROPS = [
  'direction',
  'writingMode',
  'fontFamily',
  'fontSize',
  'fontWeight',
  'fontStyle',
  'fontVariant',
  'fontStretch',
  'fontKerning',
  'fontFeatureSettings',
  'fontOpticalSizing',
  'lineHeight',
  'letterSpacing',
  'wordSpacing',
  'textAlign',
  'textIndent',
  'textTransform',
  'textRendering',
  'tabSize',
  'paddingTop',
  'paddingRight',
  'paddingBottom',
  'paddingLeft'
] as const;

const MIN_WHITESPACE_RECT_WIDTH = 8;

/**
 * Off-screen style-synchronized measurement adapter for <textarea> and <input>.
 * Separates style metric mirroring from scroll-time layout projection and skips off-screen measurements.
 */
export class FormControlAdapter implements IEditableTargetAdapter {
  readonly element: HTMLInputElement | HTMLTextAreaElement;
  readonly kind: 'textarea' | 'input';

  private readonly mirror: HTMLDivElement;
  private readonly textNode: Text;
  private lastMirroredText = '';
  private inputVerticalOffset = 0;
  private cachedBorderLeft = 0;
  private cachedBorderTop = 0;
  private isHorizontalWritingMode = true;

  constructor(
    element: HTMLInputElement | HTMLTextAreaElement,
    mirrorRoot: HTMLElement
  ) {
    this.element = element;
    this.kind = element.tagName === 'TEXTAREA' ? 'textarea' : 'input';

    this.mirror = document.createElement('div');
    this.mirror.setAttribute('aria-hidden', 'true');
    this.mirror.style.position = 'fixed';
    this.mirror.style.left = '-99999px';
    this.mirror.style.top = '0px';
    this.mirror.style.visibility = 'hidden';
    this.mirror.style.pointerEvents = 'none';
    this.mirror.style.border = '0';
    this.mirror.style.margin = '0';
    this.mirror.style.boxSizing = 'border-box';
    this.mirror.style.overflow = 'hidden';

    this.textNode = document.createTextNode('');
    this.mirror.appendChild(this.textNode);
    mirrorRoot.appendChild(this.mirror);

    this.syncStyleMetrics();
  }

  getText(): string {
    return this.element.value;
  }

  getCaretOffset(): number | null {
    return this.element.selectionStart;
  }

  isSelectionCollapsed(): boolean {
    return this.element.selectionStart === this.element.selectionEnd;
  }

  setCaretOffset(offset: number): void {
    const clamped = Math.max(0, Math.min(this.element.value.length, offset));
    this.element.focus();
    this.element.setSelectionRange(clamped, clamped);
  }

  syncStyleMetrics(): void {
    const computed = window.getComputedStyle(this.element);

    for (const prop of MIRRORED_STYLE_PROPS) {
      this.mirror.style[prop] = computed[prop];
    }

    this.cachedBorderLeft = Number.parseFloat(computed.borderLeftWidth) || 0;
    this.cachedBorderTop = Number.parseFloat(computed.borderTopWidth) || 0;
    this.isHorizontalWritingMode = !computed.writingMode || computed.writingMode.startsWith('horizontal');

    if (this.kind === 'textarea') {
      this.mirror.style.whiteSpace = 'pre-wrap';
      this.mirror.style.overflowWrap = computed.overflowWrap || 'break-word';
      this.mirror.style.wordBreak = computed.wordBreak || 'normal';
      this.mirror.style.hyphens = computed.hyphens || 'none';
    } else {
      this.mirror.style.whiteSpace = 'pre';
      this.mirror.style.overflowWrap = 'normal';
      this.mirror.style.wordBreak = 'normal';
    }

    const effectiveWidth =
      this.element.clientWidth > 0
        ? this.element.clientWidth
        : this.element.getBoundingClientRect().width;
    this.mirror.style.width = `${effectiveWidth}px`;

    if (this.kind === 'input') {
      this.inputVerticalOffset = this.computeInputVerticalCentering(computed);
    } else {
      this.inputVerticalOffset = 0;
    }
  }

  estimateVisibleTextRange(): VisibleTextRange {
    const len = this.element.value.length;
    if (this.kind === 'input' || len <= 3_000) {
      return { start: 0, end: len };
    }

    const scrollHeight = Math.max(1, this.element.scrollHeight);
    const clientHeight = Math.max(1, this.element.clientHeight);
    if (scrollHeight <= clientHeight + 2) {
      return { start: 0, end: len };
    }

    const topRatio = Math.max(0, Math.min(1, this.element.scrollTop / scrollHeight));
    const bottomRatio = Math.max(topRatio, Math.min(1, (this.element.scrollTop + clientHeight) / scrollHeight));

    return {
      start: Math.max(0, Math.floor(topRatio * len) - 1_500),
      end: Math.min(len, Math.ceil(bottomRatio * len) + 1_500)
    };
  }

  measureDiagnostics(
    diagnostics: ReadonlyArray<PresentedDiagnostic>,
    clipRect: ViewportRect
  ): ReadonlyArray<MeasuredDiagnostic> {
    if (diagnostics.length === 0 || clipRect.width <= 0 || clipRect.height <= 0) {
      return [];
    }

    const text = this.element.value;
    if (text !== this.lastMirroredText) {
      this.textNode.data = text.endsWith('\n') ? `${text}\u200B` : text;
      this.lastMirroredText = text;
    }

    const targetRect = this.element.getBoundingClientRect();
    const mirrorRect = this.mirror.getBoundingClientRect();

    const offsetX = targetRect.left + this.cachedBorderLeft - mirrorRect.left - this.element.scrollLeft;
    const offsetY =
      targetRect.top +
      this.cachedBorderTop -
      mirrorRect.top -
      this.element.scrollTop +
      this.inputVerticalOffset;

    const range = document.createRange();
    const measured: MeasuredDiagnostic[] = [];
    const maxOffset = text.length;
    const canEarlyBreakBelowFold = this.kind === 'textarea' && this.isHorizontalWritingMode;

    for (const diagnostic of diagnostics) {
      const start = Math.max(0, Math.min(maxOffset, diagnostic.span.start));
      const end = Math.max(start, Math.min(maxOffset, start + diagnostic.span.length));
      const isZeroLength = start === end;
      const rects: ViewportRect[] = [];

      if (isZeroLength) {
        const anchorRect = this.measureZeroLengthCaret(range, start, maxOffset, offsetX, offsetY);
        if (anchorRect) {
          if (canEarlyBreakBelowFold && anchorRect.top > clipRect.bottom + 240) {
            break;
          }
          if (isRectVisibleInClip(anchorRect, clipRect)) {
            rects.push(anchorRect);
          }
        }
      } else {
        range.setStart(this.textNode, start);
        range.setEnd(this.textNode, end);
        const clientRects = range.getClientRects();

        let pastBottomFold = false;
        for (let i = 0; i < clientRects.length; i++) {
          const raw = clientRects.item(i);
          if (!raw) continue;

          if (i === 0 && canEarlyBreakBelowFold && raw.top + offsetY > clipRect.bottom + 240) {
            pastBottomFold = true;
            break;
          }

          const width =
            raw.width < 1 && diagnostic.originalText.trim().length === 0
              ? MIN_WHITESPACE_RECT_WIDTH
              : raw.width;

          if (width < 1 || raw.height < 1) continue;

          const projected = makeViewportRect(
            raw.left + offsetX,
            raw.top + offsetY,
            width,
            raw.height
          );
          if (isRectVisibleInClip(projected, clipRect)) {
            rects.push(projected);
          }
        }

        if (pastBottomFold) {
          break;
        }
      }

      if (rects.length > 0) {
        measured.push({
          id: buildDiagnosticId(diagnostic),
          diagnostic,
          rects,
          isZeroLength
        });
      }
    }

    range.detach();
    return measured;
  }

  applyFix(diagnostic: PresentedDiagnostic, fix: PresentedFix): boolean {
    const currentText = this.element.value;
    if (!matchesDiagnosticOriginal(currentText, diagnostic)) {
      return false;
    }

    const atomic = buildAtomicReplacement(currentText, fix.edits);
    if (!atomic.ok) {
      return false;
    }

    const savedScrollTop = this.element.scrollTop;
    const savedScrollLeft = this.element.scrollLeft;

    this.element.focus();
    this.element.setSelectionRange(atomic.span.start, atomic.span.start + atomic.span.length);

    let appliedViaCommand = false;
    try {
      appliedViaCommand = document.execCommand('insertText', false, atomic.replacementText);
    } catch {
      appliedViaCommand = false;
    }

    if (!appliedViaCommand || this.element.value !== atomic.nextFullText) {
      this.applyValueThroughNativeSetter(atomic.nextFullText, atomic.replacementText);
      this.element.setSelectionRange(atomic.caretAfterEdit, atomic.caretAfterEdit);
    }

    this.element.scrollTop = savedScrollTop;
    this.element.scrollLeft = savedScrollLeft;
    return true;
  }

  destroy(): void {
    this.mirror.remove();
  }

  private applyValueThroughNativeSetter(nextFullText: string, insertedData: string): void {
    const prototype =
      this.kind === 'textarea' ? HTMLTextAreaElement.prototype : HTMLInputElement.prototype;
    const descriptor = Object.getOwnPropertyDescriptor(prototype, 'value');
    if (descriptor?.set) {
      descriptor.set.call(this.element, nextFullText);
    } else {
      this.element.value = nextFullText;
    }

    const inputEvent =
      typeof InputEvent === 'function'
        ? new InputEvent('input', {
            bubbles: true,
            composed: true,
            inputType: 'insertReplacementText',
            data: insertedData
          })
        : new Event('input', { bubbles: true, composed: true });

    this.element.dispatchEvent(inputEvent);
    this.element.dispatchEvent(new Event('change', { bubbles: true }));
  }

  private measureZeroLengthCaret(
    range: Range,
    offset: number,
    maxOffset: number,
    offsetX: number,
    offsetY: number
  ): ViewportRect | null {
    if (offset > 0) {
      range.setStart(this.textNode, offset - 1);
      range.setEnd(this.textNode, offset);
      const r = range.getBoundingClientRect();
      if (r.height > 0) {
        return makeViewportRect(r.right + offsetX - 3, r.top + offsetY, 6, r.height);
      }
    } else if (maxOffset > 0) {
      range.setStart(this.textNode, 0);
      range.setEnd(this.textNode, 1);
      const r = range.getBoundingClientRect();
      if (r.height > 0) {
        return makeViewportRect(r.left + offsetX - 3, r.top + offsetY, 6, r.height);
      }
    }
    return null;
  }

  private computeInputVerticalCentering(computed: CSSStyleDeclaration): number {
    const padTop = Number.parseFloat(computed.paddingTop) || 0;
    const padBottom = Number.parseFloat(computed.paddingBottom) || 0;
    const innerHeight = Math.max(0, this.element.clientHeight - padTop - padBottom);
    const fontSize = Number.parseFloat(computed.fontSize) || 14;
    const lineHeight =
      computed.lineHeight === 'normal'
        ? fontSize * 1.2
        : Number.parseFloat(computed.lineHeight) || fontSize * 1.2;

    return Math.max(0, (innerHeight - lineHeight) / 2);
  }
}
