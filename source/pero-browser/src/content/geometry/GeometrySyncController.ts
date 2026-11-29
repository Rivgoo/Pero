/**
 * Event-driven geometry synchronizer replacing legacy 60fps requestAnimationFrame polling (Fixes P-01).
 * Coalesces ResizeObserver, IntersectionObserver, MutationObserver, passive scroll, and visualViewport
 * events into at most one paint-aligned callback while consuming 0% CPU when idle.
 */
export class GeometrySyncController {
  private readonly target: HTMLElement;
  private readonly onSync: () => void;
  private readonly onThemeHintChange?: () => void;

  private resizeObserver: ResizeObserver | null = null;
  private intersectionObserver: IntersectionObserver | null = null;
  private targetMutationObserver: MutationObserver | null = null;
  private docThemeObserver: MutationObserver | null = null;

  private rafId: number | null = null;
  private destroyed = false;

  constructor(
    target: HTMLElement,
    onSync: () => void,
    onThemeHintChange?: () => void
  ) {
    this.target = target;
    this.onSync = onSync;
    this.onThemeHintChange = onThemeHintChange;
    this.bind();
  }

  scheduleSync = (): void => {
    if (this.destroyed || this.rafId !== null) return;
    this.rafId = window.requestAnimationFrame(() => {
      this.rafId = null;
      if (!this.destroyed) {
        this.onSync();
      }
    });
  };

  destroy(): void {
    this.destroyed = true;
    if (this.rafId !== null) {
      window.cancelAnimationFrame(this.rafId);
      this.rafId = null;
    }

    this.resizeObserver?.disconnect();
    this.intersectionObserver?.disconnect();
    this.targetMutationObserver?.disconnect();
    this.docThemeObserver?.disconnect();

    window.removeEventListener('scroll', this.scheduleSync, true);
    window.removeEventListener('resize', this.scheduleSync, { capture: false });
    this.target.removeEventListener('scroll', this.scheduleSync);
    window.visualViewport?.removeEventListener('resize', this.scheduleSync);
    window.visualViewport?.removeEventListener('scroll', this.scheduleSync);
  }

  private bind(): void {
    if (typeof ResizeObserver !== 'undefined') {
      this.resizeObserver = new ResizeObserver(this.scheduleSync);
      this.resizeObserver.observe(this.target);
    }

    if (typeof IntersectionObserver !== 'undefined') {
      this.intersectionObserver = new IntersectionObserver(this.scheduleSync, {
        threshold: [0, 0.01, 0.5, 1]
      });
      this.intersectionObserver.observe(this.target);
    }

    if (typeof MutationObserver !== 'undefined') {
      this.targetMutationObserver = new MutationObserver(this.scheduleSync);
      this.targetMutationObserver.observe(this.target, {
        attributes: true,
        attributeFilter: ['style', 'class', 'rows', 'cols']
      });

      if (this.onThemeHintChange) {
        const themeCallback = this.onThemeHintChange;
        this.docThemeObserver = new MutationObserver(() => {
          themeCallback();
          this.scheduleSync();
        });
        this.docThemeObserver.observe(document.documentElement, {
          attributes: true,
          attributeFilter: ['class', 'data-theme', 'data-color-mode', 'style']
        });
      }
    }

    window.addEventListener('scroll', this.scheduleSync, { capture: true, passive: true });
    window.addEventListener('resize', this.scheduleSync, { passive: true });
    this.target.addEventListener('scroll', this.scheduleSync, { passive: true });
    window.visualViewport?.addEventListener('resize', this.scheduleSync, { passive: true });
    window.visualViewport?.addEventListener('scroll', this.scheduleSync, { passive: true });
  }
}
