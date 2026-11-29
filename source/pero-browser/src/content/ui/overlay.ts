import { HydratedDiagnostic } from '../../shared/contracts';
import { copyTextStyles } from '../dom/styles';

export const OverlayClasses = {
  Container: 'pero-overlay',
  Error: 'pero-overlay__error',
  ErrorLevel: 'pero-overlay__error--error',
  WarningLevel: 'pero-overlay__error--warning',
  InfoLevel: 'pero-overlay__error--info',
  CaretAnchor: 'pero-overlay__caret'
} as const;

export class Overlay {
  private readonly element: HTMLElement;
  private readonly target: HTMLElement;
  private isDestroyed = false;

  private rafId = 0;
  private lastRect: DOMRect | null = null;
  private borderTop = 0;
  private borderLeft = 0;

  constructor(target: HTMLElement) {
    this.target = target;
    this.element = this.createOverlayElement();

    this.initializeStyles();
    this.trackPosition();
  }

  static buildErrorId(diagnostic: HydratedDiagnostic): string {
    const start = diagnostic.span.start;
    const end = start + diagnostic.span.length;
    return `${start}-${end}-${diagnostic.ruleId}`;
  }

  renderErrors(text: string, diagnostics: ReadonlyArray<HydratedDiagnostic>): void {
    if (this.isDestroyed) return;

    const fragment = document.createDocumentFragment();
    const sorted = [...diagnostics].sort((a, b) => a.span.start - b.span.start);

    let cursor = 0;
    for (const diagnostic of sorted) {
      const rawStart = Math.max(0, Math.min(text.length, diagnostic.span.start));
      const rawEnd = Math.max(rawStart, Math.min(text.length, rawStart + diagnostic.span.length));

      if (rawStart < cursor) {
        continue;
      }

      if (cursor < rawStart) {
        fragment.appendChild(document.createTextNode(text.substring(cursor, rawStart)));
      }

      fragment.appendChild(this.createDiagnosticSpan(text, diagnostic, rawStart, rawEnd));
      cursor = rawEnd;
    }

    if (cursor < text.length) {
      fragment.appendChild(document.createTextNode(text.substring(cursor)));
    }

    if (text.endsWith('\n')) {
      fragment.appendChild(document.createTextNode('\u200B'));
    }

    this.element.innerHTML = '';
    this.element.appendChild(fragment);
  }

  clear(): void {
    if (this.isDestroyed) return;
    this.element.innerHTML = '';
  }

  getElementByErrorId(id: string): HTMLElement | null {
    return this.element.querySelector(`[data-error-id="${CSS.escape(id)}"]`);
  }

  syncScroll(): void {
    if (this.isDestroyed) return;
    this.element.scrollTop = this.target.scrollTop;
    this.element.scrollLeft = this.target.scrollLeft;
  }

  destroy(): void {
    this.isDestroyed = true;
    cancelAnimationFrame(this.rafId);
    this.element.remove();
  }

  private createOverlayElement(): HTMLElement {
    const el = document.createElement('div');
    el.className = OverlayClasses.Container;
    document.body.appendChild(el);
    return el;
  }

  private createDiagnosticSpan(
    text: string,
    diagnostic: HydratedDiagnostic,
    start: number,
    end: number
  ): HTMLSpanElement {
    const span = document.createElement('span');
    const severityClass = this.resolveSeverityClass(diagnostic.severity);

    span.className = start === end
      ? `${OverlayClasses.Error} ${OverlayClasses.CaretAnchor} ${severityClass}`
      : `${OverlayClasses.Error} ${severityClass}`;

    span.dataset.errorId = Overlay.buildErrorId(diagnostic);
    span.textContent = text.substring(start, end);
    return span;
  }

  private resolveSeverityClass(severity: HydratedDiagnostic['severity']): string {
    switch (severity) {
      case 'Error':
        return OverlayClasses.ErrorLevel;
      case 'Warning':
        return OverlayClasses.WarningLevel;
      case 'Info':
        return OverlayClasses.InfoLevel;
    }
  }

  private initializeStyles(): void {
    const computed = window.getComputedStyle(this.target);
    this.borderTop = parseFloat(computed.borderTopWidth) || 0;
    this.borderLeft = parseFloat(computed.borderLeftWidth) || 0;

    copyTextStyles(this.target, this.element);
  }

  private trackPosition = (): void => {
    if (this.isDestroyed) return;

    const rect = this.target.getBoundingClientRect();

    if (rect.width > 0 && rect.height > 0) {
      if (
        !this.lastRect ||
        this.lastRect.top !== rect.top ||
        this.lastRect.left !== rect.left ||
        this.lastRect.width !== rect.width ||
        this.lastRect.height !== rect.height
      ) {
        this.syncGeometry(rect);
        this.lastRect = rect;
      }

      if (
        this.element.scrollTop !== this.target.scrollTop ||
        this.element.scrollLeft !== this.target.scrollLeft
      ) {
        this.syncScroll();
      }
    }

    this.rafId = requestAnimationFrame(this.trackPosition);
  };

  private syncGeometry(rect: DOMRect): void {
    const top = rect.top + window.scrollY + this.borderTop;
    const left = rect.left + window.scrollX + this.borderLeft;

    this.element.style.top = `${top}px`;
    this.element.style.left = `${left}px`;
    this.element.style.width = `${this.target.clientWidth}px`;
    this.element.style.height = `${this.target.clientHeight}px`;
  }
}
