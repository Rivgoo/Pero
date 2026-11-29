import type { PresentedDiagnostic, PresentedFix } from '../../shared/contracts/engine.contracts';
import {
  matchesDiagnosticOriginal,
  sortEditsForApplication
} from '../../shared/lib/text/editApplier';
import {
  isRectVisibleInClip,
  makeViewportRect,
  type ViewportRect
} from '../geometry/AncestorClipCalculator';
import { buildDiagnosticId, type MeasuredDiagnostic } from '../geometry/HitTestIndex';
import type { IEditableTargetAdapter } from './IEditableTargetAdapter';

export interface TextRunSegment<TNode = Text> {
  readonly startOffset: number;
  readonly endOffset: number;
  readonly node: TNode;
}

export interface ResolvedNodePosition<TNode = Text> {
  readonly node: TNode;
  readonly localOffset: number;
}

const BLOCK_TAGS = new Set([
  'P',
  'DIV',
  'LI',
  'H1',
  'H2',
  'H3',
  'H4',
  'H5',
  'H6',
  'BLOCKQUOTE',
  'SECTION',
  'ARTICLE',
  'TR'
]);

const SKIPPED_TAGS = new Set(['CODE', 'PRE', 'SCRIPT', 'STYLE', 'NOSCRIPT', 'SVG']);

/**
 * Pure O(log R) binary search mapping a flat projected UTF-16 offset back to a text segment + local offset.
 */
export function resolveSegmentOffset<TNode>(
  segments: ReadonlyArray<TextRunSegment<TNode>>,
  flatOffset: number,
  preferEndOfPrevious: boolean = false
): ResolvedNodePosition<TNode> | null {
  if (segments.length === 0) return null;

  let lo = 0;
  let hi = segments.length - 1;

  while (lo <= hi) {
    const mid = lo + ((hi - lo) >> 1);
    const seg = segments[mid];
    if (!seg) break;

    if (flatOffset < seg.startOffset) {
      hi = mid - 1;
    } else if (flatOffset > seg.endOffset) {
      lo = mid + 1;
    } else {
      if (flatOffset === seg.startOffset && preferEndOfPrevious && mid > 0) {
        const prev = segments[mid - 1];
        if (prev && prev.endOffset === flatOffset) {
          return { node: prev.node, localOffset: prev.endOffset - prev.startOffset };
        }
      }
      return { node: seg.node, localOffset: flatOffset - seg.startOffset };
    }
  }

  return null;
}

/**
 * Zero-DOM-mutation adapter for contenteditable editors (Gmail, Notion, ProseMirror, Lexical, TipTap, Quill).
 * Builds a virtual flat text projection with block-boundary newlines and measures live DOM Ranges.
 */
export class ContentEditableAdapter implements IEditableTargetAdapter {
  readonly element: HTMLElement;
  readonly kind = 'contenteditable' as const;

  private segments: TextRunSegment<Text>[] = [];
  private projectedText = '';

  constructor(element: HTMLElement) {
    this.element = element;
    this.rebuildProjection();
  }

  getText(): string {
    this.rebuildProjection();
    return this.projectedText;
  }

  getCaretOffset(): number | null {
    const selection = window.getSelection();
    if (!selection || selection.rangeCount === 0) return null;

    const anchorNode = selection.anchorNode;
    if (!anchorNode || !this.element.contains(anchorNode)) return null;

    this.rebuildProjection();

    if (anchorNode.nodeType === Node.TEXT_NODE) {
      for (const seg of this.segments) {
        if (seg.node === anchorNode) {
          return seg.startOffset + Math.min(selection.anchorOffset, seg.endOffset - seg.startOffset);
        }
      }
    }

    return null;
  }

  isSelectionCollapsed(): boolean {
    const selection = window.getSelection();
    return selection ? selection.isCollapsed : true;
  }

  setCaretOffset(offset: number): void {
    this.rebuildProjection();
    const pos = resolveSegmentOffset(this.segments, offset, false);
    if (!pos || !pos.node.isConnected) return;

    const range = document.createRange();
    range.setStart(pos.node, pos.localOffset);
    range.collapse(true);

    const selection = window.getSelection();
    if (selection) {
      selection.removeAllRanges();
      selection.addRange(range);
    }
    this.element.focus();
  }

  syncStyleMetrics(): void {
    // Live DOM measurement uses the editor's own layout directly
  }

  measureDiagnostics(
    diagnostics: ReadonlyArray<PresentedDiagnostic>,
    clipRect: ViewportRect
  ): ReadonlyArray<MeasuredDiagnostic> {
    if (diagnostics.length === 0 || clipRect.width <= 0 || clipRect.height <= 0) {
      return [];
    }

    this.rebuildProjection();
    const measured: MeasuredDiagnostic[] = [];
    const range = document.createRange();

    for (const diagnostic of diagnostics) {
      const start = diagnostic.span.start;
      const end = start + diagnostic.span.length;
      const isZeroLength = start === end;

      const startPos = resolveSegmentOffset(this.segments, start, false);
      const endPos = isZeroLength
        ? startPos
        : resolveSegmentOffset(this.segments, end, true);

      if (!startPos || !endPos || !startPos.node.isConnected || !endPos.node.isConnected) {
        continue;
      }

      try {
        range.setStart(startPos.node, startPos.localOffset);
        range.setEnd(endPos.node, endPos.localOffset);
      } catch {
        continue;
      }

      if (!isZeroLength && range.toString() !== diagnostic.originalText) {
        continue;
      }

      const rects: ViewportRect[] = [];
      if (isZeroLength) {
        const raw = range.getBoundingClientRect();
        if (raw.height > 0) {
          const caretRect = makeViewportRect(raw.left - 3, raw.top, 6, raw.height);
          if (isRectVisibleInClip(caretRect, clipRect)) {
            rects.push(caretRect);
          }
        }
      } else {
        const clientRects = range.getClientRects();
        for (let i = 0; i < clientRects.length; i++) {
          const raw = clientRects.item(i);
          if (!raw || raw.width < 1 || raw.height < 1) continue;
          const projected = makeViewportRect(raw.left, raw.top, raw.width, raw.height);
          if (isRectVisibleInClip(projected, clipRect)) {
            rects.push(projected);
          }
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
    this.rebuildProjection();
    if (!matchesDiagnosticOriginal(this.projectedText, diagnostic)) {
      return false;
    }

    const sortedEdits = sortEditsForApplication(fix.edits);
    const selection = window.getSelection();
    if (!selection) return false;

    this.element.focus();

    for (const edit of sortedEdits) {
      this.rebuildProjection();
      const startPos = resolveSegmentOffset(this.segments, edit.span.start, false);
      const endPos =
        edit.span.length === 0
          ? startPos
          : resolveSegmentOffset(this.segments, edit.span.start + edit.span.length, true);

      if (!startPos || !endPos || !startPos.node.isConnected || !endPos.node.isConnected) {
        return false;
      }

      const range = document.createRange();
      range.setStart(startPos.node, startPos.localOffset);
      range.setEnd(endPos.node, endPos.localOffset);

      selection.removeAllRanges();
      selection.addRange(range);

      let executed = false;
      try {
        executed = document.execCommand('insertText', false, edit.replacementText);
      } catch {
        executed = false;
      }

      if (!executed) {
        range.deleteContents();
        if (edit.replacementText.length > 0) {
          const inserted = document.createTextNode(edit.replacementText);
          range.insertNode(inserted);
          range.setStartAfter(inserted);
          range.collapse(true);
          selection.removeAllRanges();
          selection.addRange(range);
        }
        this.element.dispatchEvent(new Event('input', { bubbles: true, composed: true }));
      }
    }

    return true;
  }

  destroy(): void {
    this.segments = [];
    this.projectedText = '';
  }

  private rebuildProjection(): void {
    const segments: TextRunSegment<Text>[] = [];
    const chunks: string[] = [];
    let offset = 0;

    const pushNewLineIfNeeded = () => {
      if (chunks.length > 0 && !chunks[chunks.length - 1]?.endsWith('\n')) {
        chunks.push('\n');
        offset += 1;
      }
    };

    const walk = (node: Node) => {
      if (node.nodeType === Node.TEXT_NODE) {
        const textNode = node as Text;
        const data = textNode.data;
        if (data.length > 0) {
          segments.push({
            startOffset: offset,
            endOffset: offset + data.length,
            node: textNode
          });
          chunks.push(data);
          offset += data.length;
        }
        return;
      }

      if (node.nodeType !== Node.ELEMENT_NODE) return;
      const el = node as HTMLElement;

      if (
        el !== this.element &&
        (SKIPPED_TAGS.has(el.tagName) ||
          el.getAttribute('contenteditable') === 'false' ||
          el.classList.contains('pero-ignore'))
      ) {
        return;
      }

      if (el.tagName === 'BR') {
        chunks.push('\n');
        offset += 1;
        return;
      }

      const isBlock = el !== this.element && BLOCK_TAGS.has(el.tagName);
      if (isBlock) {
        pushNewLineIfNeeded();
      }

      for (let child = el.firstChild; child !== null; child = child.nextSibling) {
        walk(child);
      }

      if (isBlock) {
        pushNewLineIfNeeded();
      }
    };

    walk(this.element);
    this.segments = segments;
    this.projectedText = chunks.join('');
  }
}
