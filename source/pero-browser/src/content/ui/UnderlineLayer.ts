import type { UnderlineColorMode } from '../../shared/contracts/storage.contracts';
import type { DiagnosticChannel } from '../../shared/config/diagnosticChannels';
import {
  computeClipPathInset,
  type ViewportRect
} from '../geometry/AncestorClipCalculator';
import type { MeasuredDiagnostic } from '../geometry/HitTestIndex';

export class UnderlineLayer {
  private readonly container: HTMLDivElement;
  private activeDiagnosticId: string | null = null;
  private colorMode: UnderlineColorMode = 'category';

  constructor(underlinesRoot: HTMLElement) {
    this.container = document.createElement('div');
    this.container.className = 'pero-underlines-layer';
    underlinesRoot.appendChild(this.container);
  }

  setColorMode(mode: UnderlineColorMode): void {
    this.colorMode = mode;
  }

  setActiveDiagnosticId(id: string | null): void {
    if (this.activeDiagnosticId === id) return;
    this.activeDiagnosticId = id;

    const nodes = this.container.querySelectorAll<HTMLElement>('.pero-underline-seg');
    for (let i = 0; i < nodes.length; i++) {
      const el = nodes.item(i);
      if (!el) continue;
      if (id !== null && el.dataset.diagId === id) {
        el.setAttribute('data-active', 'true');
      } else {
        el.removeAttribute('data-active');
      }
    }
  }

  render(measured: ReadonlyArray<MeasuredDiagnostic>, clipRect: ViewportRect): void {
    if (measured.length === 0 || clipRect.width <= 0 || clipRect.height <= 0) {
      this.clear();
      return;
    }

    this.container.style.clipPath = computeClipPathInset(
      clipRect,
      window.innerWidth,
      window.innerHeight
    );

    const fragment = document.createDocumentFragment();

    for (const item of measured) {
      const effectiveChannel = this.resolveVisualChannel(item);
      const isWhitespaceSpan =
        !item.isZeroLength && item.diagnostic.originalText.trim().length === 0;
      const isActive = item.id === this.activeDiagnosticId;

      for (const rect of item.rects) {
        const seg = document.createElement('div');
        seg.className = 'pero-underline-seg';
        seg.dataset.diagId = item.id;
        seg.dataset.channel = effectiveChannel;
        seg.dataset.variant = item.diagnostic.underlineVariant;

        if (isWhitespaceSpan) {
          seg.dataset.whitespace = 'true';
        }
        if (isActive) {
          seg.dataset.active = 'true';
        }

        seg.style.left = `${rect.left}px`;
        seg.style.top = `${rect.top}px`;
        seg.style.width = `${rect.width}px`;
        seg.style.height = `${rect.height}px`;

        const marker = document.createElement('span');
        marker.className = item.isZeroLength ? 'pero-underline-caret' : 'pero-underline-bar';
        seg.appendChild(marker);

        fragment.appendChild(seg);
      }
    }

    this.container.replaceChildren(fragment);
  }

  clear(): void {
    this.container.replaceChildren();
  }

  destroy(): void {
    this.container.remove();
  }

  private resolveVisualChannel(item: MeasuredDiagnostic): DiagnosticChannel {
    if (this.colorMode === 'category') {
      return item.diagnostic.channel;
    }
    switch (item.diagnostic.severity) {
      case 'Error':
        return 'spelling';
      case 'Warning':
        return 'grammar';
      case 'Info':
        return 'mechanics';
    }
  }
}
