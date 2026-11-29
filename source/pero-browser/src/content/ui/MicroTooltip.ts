/**
 * Top-Layer hover/focus micro-tooltip rendered inside the Shadow Root
 * for compact header icon actions ([+], [⊘], [i]).
 * Promoted via popover="manual" so it always paints strictly above CorrectionPopover.
 */
export class MicroTooltip {
  private readonly element: HTMLDivElement;

  constructor(container: HTMLElement) {
    this.element = document.createElement('div');
    this.element.className = 'pero-micro-tooltip';
    this.element.setAttribute('role', 'tooltip');
    this.element.setAttribute('popover', 'manual');
    container.appendChild(this.element);
  }

  attach(target: HTMLElement, textProvider: () => string): void {
    const show = () => {
      const text = textProvider();
      if (!text) return;

      this.element.textContent = text;
      this.showTopLayer();

      const targetRect = target.getBoundingClientRect();
      const tipRect = this.element.getBoundingClientRect();
      const tipW = tipRect.width || 120;
      const tipH = tipRect.height || 24;

      const idealLeft = targetRect.left + targetRect.width / 2 - tipW / 2;
      const clampedLeft = Math.max(8, Math.min(idealLeft, window.innerWidth - tipW - 8));

      const fitsAbove = targetRect.top - tipH - 8 >= 8;
      const top = fitsAbove ? targetRect.top - tipH - 7 : targetRect.bottom + 7;

      this.element.style.left = `${Math.round(clampedLeft)}px`;
      this.element.style.top = `${Math.round(top)}px`;
      this.element.setAttribute('data-visible', 'true');
    };

    const hide = () => {
      this.hide();
    };

    target.addEventListener('pointerenter', show);
    target.addEventListener('pointerleave', hide);
    target.addEventListener('focus', show);
    target.addEventListener('blur', hide);
    target.addEventListener('pointerdown', hide);
  }

  hide(): void {
    this.element.removeAttribute('data-visible');
    if (typeof this.element.hidePopover === 'function') {
      try {
        if (this.element.matches(':popover-open')) {
          this.element.hidePopover();
        }
      } catch {
        // Ignore if already closed
      }
    }
  }

  destroy(): void {
    this.hide();
    this.element.remove();
  }

  private showTopLayer(): void {
    if (typeof this.element.showPopover === 'function') {
      try {
        if (!this.element.matches(':popover-open')) {
          this.element.showPopover();
        }
      } catch {
        // Fallback relies on fixed positioning
      }
    }
  }
}
