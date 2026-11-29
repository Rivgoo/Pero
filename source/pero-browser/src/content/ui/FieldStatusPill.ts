import { computePosition, flip, offset, shift } from '@floating-ui/dom';
import type { PresentedDiagnostic } from '../../shared/contracts/engine.contracts';
import type { ViewportRect } from '../geometry/AncestorClipCalculator';
import { ShadowIcons } from './icons/shadowIcons';

export interface FieldStatusPillCallbacks {
  readonly hostname: string;
  readonly onStepIssue: (direction: 1 | -1) => void;
  readonly onMuteFieldSession: () => void;
  readonly onMuteFieldPersistent: () => void;
  readonly onDisableSite: () => void;
  readonly onOpenSettings: () => void;
}

export class FieldStatusPill {
  private readonly pill: HTMLButtonElement;
  private readonly menu: HTMLDivElement;
  private readonly callbacks: FieldStatusPillCallbacks;

  private isVisible = true;
  private isMenuOpen = false;
  private issueCount = 0;

  constructor(root: HTMLElement, callbacks: FieldStatusPillCallbacks) {
    this.callbacks = callbacks;

    this.pill = document.createElement('button');
    this.pill.type = 'button';
    this.pill.className = 'pero-status-pill';
    this.pill.setAttribute('aria-label', 'Статус перевірки Pero');
    this.pill.style.display = 'none';

    this.pill.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      e.stopPropagation();
    });
    this.pill.addEventListener('click', (e) => {
      e.stopPropagation();
      this.toggleMenu();
    });

    this.menu = document.createElement('div');
    this.menu.className = 'pero-field-menu';
    this.menu.setAttribute('popover', 'manual');
    this.menu.setAttribute('role', 'menu');

    root.append(this.pill, this.menu);
  }

  setEnabled(enabled: boolean): void {
    this.isVisible = enabled;
    if (!enabled) {
      this.pill.style.display = 'none';
      this.closeMenu();
    }
  }

  setChecking(): void {
    this.pill.setAttribute('data-state', 'checking');
    this.pill.innerHTML = `${ShadowIcons.feather(13)}<span class="pero-status-spinner"></span>`;
  }

  setDiagnostics(diagnostics: ReadonlyArray<PresentedDiagnostic>): void {
    this.issueCount = diagnostics.length;

    if (diagnostics.length === 0) {
      this.pill.setAttribute('data-state', 'clean');
      this.pill.innerHTML = `${ShadowIcons.feather(13)}${ShadowIcons.check(13)}`;
      if (this.isMenuOpen) this.renderMenu();
      return;
    }

    const hasError = diagnostics.some((d) => d.severity === 'Error');
    this.pill.setAttribute('data-state', hasError ? 'issues' : 'warnings');
    this.pill.innerHTML = `${ShadowIcons.feather(13)}<span>${diagnostics.length}</span>`;
    if (this.isMenuOpen) this.renderMenu();
  }

  syncPosition(clipRect: ViewportRect): void {
    if (!this.isVisible || clipRect.width < 120 || clipRect.height < 44) {
      this.pill.style.display = 'none';
      this.closeMenu();
      return;
    }

    this.pill.style.display = 'inline-flex';
    const pillW = this.pill.offsetWidth || 44;
    const pillH = this.pill.offsetHeight || 24;
    const left = Math.max(8, clipRect.right - pillW - 8);
    const top = Math.max(8, clipRect.bottom - pillH - 8);

    this.pill.style.left = `${Math.round(left)}px`;
    this.pill.style.top = `${Math.round(top)}px`;

    if (this.isMenuOpen) {
      void this.positionMenu();
    }
  }

  closeMenu(): void {
    if (!this.isMenuOpen) return;
    this.isMenuOpen = false;
    this.menu.removeAttribute('data-open');
    if (typeof this.menu.hidePopover === 'function') {
      try {
        if (this.menu.matches(':popover-open')) {
          this.menu.hidePopover();
        }
      } catch {
        // Ignore already hidden popover
      }
    }
  }

  destroy(): void {
    this.closeMenu();
    this.pill.remove();
    this.menu.remove();
  }

  private toggleMenu(): void {
    if (this.isMenuOpen) {
      this.closeMenu();
      return;
    }
    this.isMenuOpen = true;
    this.renderMenu();
    this.menu.setAttribute('data-open', 'true');
    if (typeof this.menu.showPopover === 'function') {
      try {
        if (!this.menu.matches(':popover-open')) {
          this.menu.showPopover();
        }
      } catch {
        // Fallback fixed z-index
      }
    }
    void this.positionMenu();
  }

  private renderMenu(): void {
    this.menu.replaceChildren();

    const header = document.createElement('div');
    header.className = 'pero-field-menu__header';

    const summary = document.createElement('span');
    summary.textContent =
      this.issueCount === 0 ? 'Помилок не знайдено' : `Зауважень: ${this.issueCount}`;
    header.appendChild(summary);

    if (this.issueCount > 0) {
      const nav = document.createElement('div');
      nav.className = 'pero-field-menu__nav';

      const prevBtn = document.createElement('button');
      prevBtn.type = 'button';
      prevBtn.className = 'pero-icon-btn';
      prevBtn.setAttribute('aria-label', 'Попереднє зауваження');
      prevBtn.innerHTML = ShadowIcons.chevronUp(14);
      prevBtn.addEventListener('pointerdown', (e) => e.preventDefault());
      prevBtn.addEventListener('click', (e) => {
        e.stopPropagation();
        this.callbacks.onStepIssue(-1);
        this.closeMenu();
      });

      const nextBtn = document.createElement('button');
      nextBtn.type = 'button';
      nextBtn.className = 'pero-icon-btn';
      nextBtn.setAttribute('aria-label', 'Наступне зауваження');
      nextBtn.innerHTML = ShadowIcons.chevronDown(14);
      nextBtn.addEventListener('pointerdown', (e) => e.preventDefault());
      nextBtn.addEventListener('click', (e) => {
        e.stopPropagation();
        this.callbacks.onStepIssue(1);
        this.closeMenu();
      });

      nav.append(prevBtn, nextBtn);
      header.appendChild(nav);
    }

    this.menu.appendChild(header);

    this.menu.appendChild(
      this.createMenuItem(ShadowIcons.eyeOff(14), 'Вимкнути для поля (до перезавантаження)', false, () => {
        this.callbacks.onMuteFieldSession();
        this.closeMenu();
      })
    );

    this.menu.appendChild(
      this.createMenuItem(ShadowIcons.ban(14), 'Запам’ятати вимкнення поля', false, () => {
        this.callbacks.onMuteFieldPersistent();
        this.closeMenu();
      })
    );

    if (this.callbacks.hostname) {
      this.menu.appendChild(
        this.createMenuItem(
          ShadowIcons.globeOff(14),
          `Призупинити на ${this.callbacks.hostname}`,
          true,
          () => {
            this.callbacks.onDisableSite();
            this.closeMenu();
          }
        )
      );
    }

    this.menu.appendChild(
      this.createMenuItem(ShadowIcons.settings(14), 'Налаштування правил…', false, () => {
        this.callbacks.onOpenSettings();
        this.closeMenu();
      })
    );
  }

  private createMenuItem(
    iconMarkup: string,
    label: string,
    danger: boolean,
    onClick: () => void
  ): HTMLButtonElement {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'pero-field-menu__item';
    btn.setAttribute('role', 'menuitem');
    if (danger) btn.setAttribute('data-danger', 'true');
    btn.innerHTML = `${iconMarkup}<span>${label}</span>`;

    btn.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      e.stopPropagation();
    });
    btn.addEventListener('click', (e) => {
      e.stopPropagation();
      onClick();
    });
    return btn;
  }

  private async positionMenu(): Promise<void> {
    const { x, y } = await computePosition(this.pill, this.menu, {
      strategy: 'fixed',
      placement: 'top-end',
      middleware: [offset(6), flip({ padding: 10 }), shift({ padding: 10 })]
    });
    this.menu.style.left = `${Math.round(x)}px`;
    this.menu.style.top = `${Math.round(y)}px`;
  }
}
