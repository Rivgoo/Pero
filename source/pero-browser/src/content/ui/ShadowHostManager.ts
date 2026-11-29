import type { ResolvedTheme } from '../../shared/contracts/storage.contracts';
import shadowCss from './styles/shadowBundle.css?inline';

const HOST_TAG_NAME = 'pero-overlay-root';

/**
 * Single hermetic Shadow DOM host mounted on document.documentElement.
 * Provides zero CSS leakage to/from the host website and composedPath() identity checks (Fixes B-01).
 */
export class ShadowHostManager {
  private static instance: ShadowHostManager | null = null;

  readonly host: HTMLElement;
  readonly shadowRoot: ShadowRoot;
  readonly underlinesRoot: HTMLDivElement;
  readonly popoverRoot: HTMLDivElement;
  readonly statusPillRoot: HTMLDivElement;
  readonly mirrorRoot: HTMLDivElement;

  private constructor() {
    this.host = document.createElement(HOST_TAG_NAME);
    this.host.setAttribute('data-pero-ui', 'true');
    this.host.setAttribute('data-theme', 'light');
    this.host.style.position = 'fixed';
    this.host.style.inset = '0';
    this.host.style.pointerEvents = 'none';
    this.host.style.zIndex = '2147483640';

    this.shadowRoot = this.host.attachShadow({ mode: 'open' });
    this.attachStyles(shadowCss);

    this.mirrorRoot = document.createElement('div');
    this.underlinesRoot = document.createElement('div');
    this.statusPillRoot = document.createElement('div');
    this.popoverRoot = document.createElement('div');

    this.shadowRoot.append(
      this.mirrorRoot,
      this.underlinesRoot,
      this.statusPillRoot,
      this.popoverRoot
    );

    document.documentElement.appendChild(this.host);
  }

  static getInstance(): ShadowHostManager {
    if (!ShadowHostManager.instance || !ShadowHostManager.instance.host.isConnected) {
      ShadowHostManager.instance = new ShadowHostManager();
    }
    return ShadowHostManager.instance;
  }

  setTheme(theme: ResolvedTheme): void {
    this.host.setAttribute('data-theme', theme);
  }

  containsEvent(event: Event): boolean {
    if (typeof event.composedPath === 'function') {
      const path = event.composedPath();
      if (path.includes(this.host) || path.includes(this.shadowRoot)) {
        return true;
      }
    }
    const target = event.target as Node | null;
    return Boolean(target && (target === this.host || this.shadowRoot.contains(target)));
  }

  private attachStyles(cssText: string): void {
    try {
      const sheet = new CSSStyleSheet();
      sheet.replaceSync(cssText);
      this.shadowRoot.adoptedStyleSheets = [sheet];
    } catch {
      const styleEl = document.createElement('style');
      styleEl.textContent = cssText;
      this.shadowRoot.appendChild(styleEl);
    }
  }
}
