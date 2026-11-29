import { autoUpdate, computePosition, flip, offset, shift } from '@floating-ui/dom';
import { IssuePresenter } from '../../core/i18n/IssuePresenter';
import type {
  FixIconHint,
  PresentedDiagnostic,
  PresentedFix
} from '../../shared/contracts/engine.contracts';
import { makeViewportRect, type ViewportRect } from '../geometry/AncestorClipCalculator';
import type { MeasuredDiagnostic } from '../geometry/HitTestIndex';
import {
  CorrectionPopoverFsm,
  isPointInSafeHoverCorridor,
  POPOVER_TIMINGS
} from './CorrectionPopoverFsm';
import { ShadowIcons } from './icons/shadowIcons';
import { MicroTooltip } from './MicroTooltip';

export interface CorrectionPopoverCallbacks {
  readonly onApplyFix: (diagnostic: PresentedDiagnostic, fix: PresentedFix) => void;
  readonly onAddToDictionary: (word: string) => Promise<void> | void;
  readonly onIgnoreSession: (diagnostic: PresentedDiagnostic) => void;
  readonly onDisableRule: (ruleId: string) => Promise<void> | void;
  readonly onActiveChanged: (diagnosticId: string | null) => void;
  readonly onReturnFocusToEditor: () => void;
}

export class CorrectionPopover {
  private readonly element: HTMLDivElement;
  private readonly microTooltip: MicroTooltip;
  private readonly fsm = new CorrectionPopoverFsm();
  private readonly callbacks: CorrectionPopoverCallbacks;
  private readonly anchorContextElement: HTMLElement;

  private activeMeasured: MeasuredDiagnostic | null = null;
  private armTimer: number | null = null;
  private leaveTimer: number | null = null;
  private cleanupAutoUpdate: (() => void) | null = null;
  private pointerInsidePopover = false;

  constructor(
    popoverRoot: HTMLElement,
    anchorContextElement: HTMLElement,
    callbacks: CorrectionPopoverCallbacks
  ) {
    this.anchorContextElement = anchorContextElement;
    this.callbacks = callbacks;

    this.element = document.createElement('div');
    this.element.className = 'pero-popover';
    this.element.setAttribute('role', 'dialog');
    this.element.setAttribute('aria-label', 'Підказка Pero');
    this.element.setAttribute('popover', 'manual');

    this.element.addEventListener('pointerenter', this.handlePopoverPointerEnter);
    this.element.addEventListener('pointerleave', this.handlePopoverPointerLeave);
    this.element.addEventListener('pointerdown', this.handlePopoverPointerDown);
    this.element.addEventListener('keydown', this.handlePopoverKeyDown);

    popoverRoot.appendChild(this.element);
    this.microTooltip = new MicroTooltip(popoverRoot);
  }

  getActiveDiagnosticId(): string | null {
    return this.fsm.getSnapshot().diagnosticId;
  }

  isOpen(): boolean {
    return this.fsm.isOpen();
  }

  isPointerInside(): boolean {
    return this.pointerInsidePopover;
  }

  containsPoint(clientX: number, clientY: number): boolean {
    if (!this.fsm.isOpen()) return false;
    const rect = this.element.getBoundingClientRect();
    if (rect.width <= 0 || rect.height <= 0) return false;
    return (
      clientX >= rect.left &&
      clientX <= rect.right &&
      clientY >= rect.top &&
      clientY <= rect.bottom
    );
  }

  handleUnderlineHover(measured: MeasuredDiagnostic): void {
    this.clearLeaveTimer();
    const result = this.fsm.hoverEnterUnderline(measured.id);
    if (result.action === 'none') {
      return;
    }

    this.clearArmTimer();
    this.activeMeasured = measured;
    this.armTimer = window.setTimeout(() => {
      this.armTimer = null;
      if (this.fsm.hoverArmElapsed() && this.activeMeasured) {
        this.openRendered(this.activeMeasured, false);
      }
    }, result.delayMs);
  }

  handlePointerMovedOutsideUnderlines(clientX: number, clientY: number): void {
    if (this.pointerInsidePopover || this.containsPoint(clientX, clientY)) {
      this.clearLeaveTimer();
      return;
    }

    const snap = this.fsm.getSnapshot();
    if (snap.state === 'OPEN_HOVER' && this.activeMeasured) {
      const anchorRect = this.activeMeasured.rects[0];
      const popRaw = this.element.getBoundingClientRect();
      const popRect = makeViewportRect(popRaw.left, popRaw.top, popRaw.width, popRaw.height);

      if (
        anchorRect &&
        popRect.width > 0 &&
        isPointInSafeHoverCorridor(clientX, clientY, anchorRect, popRect)
      ) {
        this.clearLeaveTimer();
        return;
      }
    }

    const action = this.fsm.hoverLeaveToVoid();
    if (action === 'cancel-arm') {
      this.clearArmTimer();
    } else if (action === 'schedule-close') {
      this.scheduleLeaveClose();
    }
  }

  openPinned(measured: MeasuredDiagnostic): void {
    this.clearTimers();
    this.activeMeasured = measured;
    const alreadyOpenSame = this.fsm.clickOpen(measured.id);
    if (alreadyOpenSame) {
      void this.reposition();
      return;
    }
    this.openRendered(measured, false);
  }

  openKeyboard(measured: MeasuredDiagnostic): void {
    this.clearTimers();
    this.activeMeasured = measured;
    this.fsm.keyboardOpen(measured.id);
    this.openRendered(measured, true);
  }

  syncMeasuredAnchor(measured: MeasuredDiagnostic | undefined): void {
    if (!this.fsm.isOpen()) return;
    if (!measured || measured.rects.length === 0) {
      this.dismiss();
      return;
    }
    this.activeMeasured = measured;
    void this.reposition();
  }

  dismiss(): void {
    this.clearTimers();
    this.fsm.dismiss();
    this.activeMeasured = null;
    this.pointerInsidePopover = false;
    this.microTooltip.hide();
    this.stopAutoUpdate();
    this.hideNativePopover();
    this.element.removeAttribute('data-open');
    this.callbacks.onActiveChanged(null);
  }

  destroy(): void {
    this.dismiss();
    this.element.removeEventListener('pointerenter', this.handlePopoverPointerEnter);
    this.element.removeEventListener('pointerleave', this.handlePopoverPointerLeave);
    this.element.removeEventListener('pointerdown', this.handlePopoverPointerDown);
    this.element.removeEventListener('keydown', this.handlePopoverKeyDown);
    this.microTooltip.destroy();
    this.element.remove();
  }

  private openRendered(measured: MeasuredDiagnostic, moveFocusIntoCard: boolean): void {
    this.renderCard(measured.diagnostic, this.fsm.getSnapshot().state === 'OPEN_KEYBOARD');
    this.element.setAttribute('data-channel', measured.diagnostic.channel);
    this.element.setAttribute('data-open', 'true');
    this.showNativePopover();
    this.callbacks.onActiveChanged(measured.id);

    this.startAutoUpdate();
    void this.reposition();

    if (moveFocusIntoCard) {
      const firstAction = this.element.querySelector<HTMLButtonElement>(
        '.pero-fix-pill, .pero-icon-btn'
      );
      firstAction?.focus();
    }
  }

  private renderCard(diagnostic: PresentedDiagnostic, showKeycaps: boolean): void {
    this.microTooltip.hide();
    this.element.replaceChildren();

    const inner = document.createElement('div');
    inner.className = 'pero-popover__inner';

    const infoDrawer = this.createInfoDrawer(diagnostic);
    const header = this.createHeader(diagnostic, infoDrawer);

    const title = document.createElement('div');
    title.className = 'pero-popover__title';
    title.textContent = diagnostic.title;

    inner.append(header, title);

    if (diagnostic.hydratedFixes.length > 0) {
      inner.appendChild(this.createFixesRow(diagnostic, showKeycaps));
    } else {
      inner.appendChild(this.createZeroFixActions(diagnostic));
    }

    // Info drawer sits cleanly below fixes so toggling [i] never shifts fix buttons under the cursor
    inner.appendChild(infoDrawer);

    this.element.appendChild(inner);
  }

  private createHeader(
    diagnostic: PresentedDiagnostic,
    infoDrawer: HTMLDivElement
  ): HTMLDivElement {
    const header = document.createElement('div');
    header.className = 'pero-popover__header';

    const meta = document.createElement('div');
    meta.className = 'pero-popover__meta';

    const dot = document.createElement('span');
    dot.className = 'pero-popover__dot';
    const category = document.createElement('span');
    category.className = 'pero-popover__category';
    category.textContent = IssuePresenter.getCategoryLabel(diagnostic.category);
    meta.append(dot, category);

    const rail = document.createElement('div');
    rail.className = 'pero-popover__actions-rail';

    const canAddDict =
      diagnostic.category === 'Spelling' &&
      diagnostic.originalText.trim().length > 0 &&
      diagnostic.hydratedFixes.length > 0;

    if (canAddDict) {
      const word = diagnostic.originalText.trim();
      const addBtn = this.createHeaderIconButton(
        ShadowIcons.plus(14),
        () => IssuePresenter.getAddToDictionaryLabel(word),
        () => {
          addBtn.innerHTML = ShadowIcons.check(14);
          addBtn.setAttribute('data-success', 'true');
          void Promise.resolve(this.callbacks.onAddToDictionary(word)).finally(() => {
            window.setTimeout(() => this.dismiss(), 180);
          });
        }
      );
      rail.appendChild(addBtn);
    }

    if (diagnostic.hydratedFixes.length > 0) {
      const ignoreLabel =
        diagnostic.category === 'Spelling'
          ? IssuePresenter.getIgnoreSessionLabel(diagnostic.originalText)
          : IssuePresenter.getIgnoreSessionLabel();

      const ignoreBtn = this.createHeaderIconButton(
        ShadowIcons.eyeOff(14),
        () => ignoreLabel,
        () => {
          this.callbacks.onIgnoreSession(diagnostic);
          this.dismiss();
        }
      );
      rail.appendChild(ignoreBtn);
    }

    const infoBtn = this.createHeaderIconButton(
      ShadowIcons.info(14),
      () =>
        this.fsm.getSnapshot().infoExpanded ? 'Сховати пояснення' : 'Пояснення правила',
      () => {
        const expanded = this.fsm.toggleInfoExpanded();
        infoDrawer.setAttribute('data-open', String(expanded));
        infoBtn.setAttribute('data-active', String(expanded));
        infoBtn.setAttribute('aria-expanded', String(expanded));
        void this.reposition();
      }
    );
    infoBtn.setAttribute('aria-expanded', String(this.fsm.getSnapshot().infoExpanded));
    if (this.fsm.getSnapshot().infoExpanded) {
      infoBtn.setAttribute('data-active', 'true');
    }
    rail.appendChild(infoBtn);

    header.append(meta, rail);
    return header;
  }

  private createHeaderIconButton(
    svgMarkup: string,
    tooltipTextProvider: () => string,
    onClick: () => void
  ): HTMLButtonElement {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'pero-icon-btn';
    btn.setAttribute('aria-label', tooltipTextProvider());
    btn.innerHTML = svgMarkup;

    btn.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      e.stopPropagation();
    });
    btn.addEventListener('click', (e) => {
      e.stopPropagation();
      onClick();
    });

    this.microTooltip.attach(btn, tooltipTextProvider);
    return btn;
  }

  private createInfoDrawer(diagnostic: PresentedDiagnostic): HTMLDivElement {
    const drawer = document.createElement('div');
    drawer.className = 'pero-popover__info-drawer';
    if (this.fsm.getSnapshot().infoExpanded) {
      drawer.setAttribute('data-open', 'true');
    }

    const desc = document.createElement('div');
    desc.textContent = diagnostic.description;

    const footer = document.createElement('div');
    footer.className = 'pero-popover__info-footer';

    const meta = document.createElement('span');
    meta.className = 'pero-popover__rule-meta';
    meta.textContent = `${IssuePresenter.getSeverityLabel(diagnostic.severity)} · ${diagnostic.ruleId}`;

    const disableBtn = document.createElement('button');
    disableBtn.type = 'button';
    disableBtn.className = 'pero-popover__disable-rule';
    disableBtn.innerHTML = `${ShadowIcons.ban(12)}<span>${IssuePresenter.getDisableRuleLabel()}</span>`;
    disableBtn.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      e.stopPropagation();
    });
    disableBtn.addEventListener('click', (e) => {
      e.stopPropagation();
      void Promise.resolve(this.callbacks.onDisableRule(diagnostic.ruleId)).finally(() => {
        this.dismiss();
      });
    });

    footer.append(meta, disableBtn);
    drawer.append(desc, footer);
    return drawer;
  }

  private createFixesRow(
    diagnostic: PresentedDiagnostic,
    showKeycaps: boolean
  ): HTMLDivElement {
    const row = document.createElement('div');
    row.className = 'pero-popover__fixes';

    diagnostic.hydratedFixes.forEach((fix, index) => {
      const pill = document.createElement('button');
      pill.type = 'button';
      pill.className = 'pero-fix-pill';
      pill.setAttribute('data-tone', fix.tone);

      if (showKeycaps && index < 5) {
        const keycap = document.createElement('span');
        keycap.className = 'pero-fix-pill__keycap';
        keycap.textContent = String(index + 1);
        pill.appendChild(keycap);
      }

      const iconSvg = this.resolveFixIcon(fix.iconHint);
      if (iconSvg) {
        const iconSpan = document.createElement('span');
        iconSpan.style.display = 'inline-flex';
        iconSpan.innerHTML = iconSvg;
        pill.appendChild(iconSpan);
      }

      if (fix.previewBefore) {
        const before = document.createElement('span');
        before.className = 'pero-fix-pill__before';
        before.textContent = fix.previewBefore;

        const arrow = document.createElement('span');
        arrow.className = 'pero-fix-pill__arrow';
        arrow.textContent = '→';

        pill.append(before, arrow);
      }

      const label = document.createElement('span');
      label.textContent = fix.label;
      pill.appendChild(label);

      if (fix.secondaryHint) {
        const hint = document.createElement('span');
        hint.className = 'pero-fix-pill__hint';
        hint.textContent = fix.secondaryHint;
        pill.appendChild(hint);
      }

      pill.addEventListener('pointerdown', (e) => {
        e.preventDefault();
        e.stopPropagation();
      });
      pill.addEventListener('click', (e) => {
        e.stopPropagation();
        this.triggerFix(diagnostic, fix);
      });

      row.appendChild(pill);
    });

    return row;
  }

  private createZeroFixActions(diagnostic: PresentedDiagnostic): DocumentFragment {
    const frag = document.createDocumentFragment();

    const desc = document.createElement('div');
    desc.className = 'pero-popover__unknown-desc';
    desc.textContent = diagnostic.description;
    frag.appendChild(desc);

    const row = document.createElement('div');
    row.className = 'pero-popover__fixes';

    if (diagnostic.category === 'Spelling' && diagnostic.originalText.trim().length > 0) {
      const word = diagnostic.originalText.trim();
      const addPill = document.createElement('button');
      addPill.type = 'button';
      addPill.className = 'pero-fix-pill';
      addPill.setAttribute('data-tone', 'primary');
      addPill.innerHTML = `${ShadowIcons.plus(14)}<span>Додати «${this.escapeHtml(word)}»</span>`;
      addPill.addEventListener('pointerdown', (e) => {
        e.preventDefault();
        e.stopPropagation();
      });
      addPill.addEventListener('click', (e) => {
        e.stopPropagation();
        void Promise.resolve(this.callbacks.onAddToDictionary(word)).finally(() => {
          this.dismiss();
        });
      });
      row.appendChild(addPill);
    }

    const ignorePill = document.createElement('button');
    ignorePill.type = 'button';
    ignorePill.className = 'pero-fix-pill';
    ignorePill.setAttribute('data-tone', 'secondary');
    ignorePill.innerHTML = `${ShadowIcons.eyeOff(14)}<span>Пропустити</span>`;
    ignorePill.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      e.stopPropagation();
    });
    ignorePill.addEventListener('click', (e) => {
      e.stopPropagation();
      this.callbacks.onIgnoreSession(diagnostic);
      this.dismiss();
    });
    row.appendChild(ignorePill);

    frag.appendChild(row);
    return frag;
  }

  private triggerFix(diagnostic: PresentedDiagnostic, fix: PresentedFix): void {
    this.fsm.beginApplyingFix();
    try {
      this.callbacks.onApplyFix(diagnostic, fix);
    } finally {
      this.fsm.finishApplyingFix();
      this.dismiss();
    }
  }

  private resolveFixIcon(hint: FixIconHint): string | null {
    switch (hint) {
      case 'delete':
        return ShadowIcons.trash(13);
      case 'space':
        return ShadowIcons.space(13);
      case 'split':
        return ShadowIcons.split(13);
      case 'merge':
        return ShadowIcons.merge(13);
      case 'insert':
        return ShadowIcons.insert(13);
      case 'none':
        return null;
    }
  }

  private handlePopoverPointerDown = (event: PointerEvent): void => {
    // Clicking neutral padding inside the popover must never steal focus from the editor
    event.preventDefault();
    event.stopPropagation();
  };

  private handlePopoverPointerEnter = (): void => {
    this.pointerInsidePopover = true;
    this.clearLeaveTimer();
  };

  private handlePopoverPointerLeave = (): void => {
    this.pointerInsidePopover = false;
    if (this.fsm.getSnapshot().state === 'OPEN_HOVER') {
      this.scheduleLeaveClose();
    }
  };

  private handlePopoverKeyDown = (event: KeyboardEvent): void => {
    if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      this.dismiss();
      this.callbacks.onReturnFocusToEditor();
      return;
    }

    if (event.key >= '1' && event.key <= '5' && this.activeMeasured) {
      const idx = Number.parseInt(event.key, 10) - 1;
      const fix = this.activeMeasured.diagnostic.hydratedFixes[idx];
      if (fix) {
        event.preventDefault();
        event.stopPropagation();
        this.triggerFix(this.activeMeasured.diagnostic, fix);
      }
    }
  };

  private startAutoUpdate(): void {
    this.stopAutoUpdate();
    const virtualRef = this.buildVirtualReference();
    this.cleanupAutoUpdate = autoUpdate(virtualRef, this.element, () => {
      void this.reposition();
    });
  }

  private stopAutoUpdate(): void {
    if (this.cleanupAutoUpdate) {
      this.cleanupAutoUpdate();
      this.cleanupAutoUpdate = null;
    }
  }

  private buildVirtualReference() {
    return {
      contextElement: this.anchorContextElement,
      getBoundingClientRect: (): DOMRect => {
        const rect: ViewportRect = this.activeMeasured?.rects[0] ?? makeViewportRect(0, 0, 0, 0);
        return new DOMRect(rect.left, rect.top, rect.width, rect.height);
      },
      getClientRects: (): DOMRectList => {
        const rects = (this.activeMeasured?.rects ?? []).map(
          (r) => new DOMRect(r.left, r.top, r.width, r.height)
        );
        return {
          length: rects.length,
          item: (index: number) => rects[index] ?? null,
          [Symbol.iterator]: () => rects[Symbol.iterator]()
        } as DOMRectList;
      }
    };
  }

  private async reposition(): Promise<void> {
    if (!this.activeMeasured || !this.fsm.isOpen()) return;
    const primaryRect = this.activeMeasured.rects[0];
    if (!primaryRect || (primaryRect.width <= 0 && primaryRect.height <= 0)) {
      this.dismiss();
      return;
    }

    const { x, y } = await computePosition(this.buildVirtualReference(), this.element, {
      strategy: 'fixed',
      placement: 'bottom-start',
      middleware: [
        offset(6),
        flip({
          fallbackPlacements: ['top-start', 'bottom-end', 'top-end'],
          padding: 12
        }),
        shift({ padding: 12 })
      ]
    });

    this.element.style.left = `${Math.round(x)}px`;
    this.element.style.top = `${Math.round(y)}px`;
  }

  private showNativePopover(): void {
    if (typeof this.element.showPopover === 'function') {
      try {
        if (!this.element.matches(':popover-open')) {
          this.element.showPopover();
        }
      } catch {
        // Fallback relies on fixed positioning + max z-index
      }
    }
  }

  private hideNativePopover(): void {
    if (typeof this.element.hidePopover === 'function') {
      try {
        if (this.element.matches(':popover-open')) {
          this.element.hidePopover();
        }
      } catch {
        // Ignore if already hidden
      }
    }
  }

  private scheduleLeaveClose(): void {
    this.clearLeaveTimer();
    this.leaveTimer = window.setTimeout(() => {
      this.leaveTimer = null;
      if (!this.pointerInsidePopover && this.fsm.hoverGraceExpired()) {
        this.dismiss();
      }
    }, POPOVER_TIMINGS.LeaveGraceMs);
  }

  private clearArmTimer(): void {
    if (this.armTimer !== null) {
      window.clearTimeout(this.armTimer);
      this.armTimer = null;
    }
  }

  private clearLeaveTimer(): void {
    if (this.leaveTimer !== null) {
      window.clearTimeout(this.leaveTimer);
      this.leaveTimer = null;
    }
  }

  private clearTimers(): void {
    this.clearArmTimer();
    this.clearLeaveTimer();
  }

  private escapeHtml(value: string): string {
    return value
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;');
  }
}
