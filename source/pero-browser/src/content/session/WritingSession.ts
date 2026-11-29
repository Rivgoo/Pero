import { IssuePresenter } from '../../core/i18n/IssuePresenter';
import { EngineClient } from '../../core/services/EngineClient';
import { storageRepository } from '../../core/services/StorageRepository';
import { resolveThemeMode } from '../../core/services/ThemeService';
import { ENGINE_LIMITS } from '../../shared/config/constants';
import type {
  PresentedDiagnostic,
  PresentedFix
} from '../../shared/contracts/engine.contracts';
import type { PeroPreferences } from '../../shared/contracts/storage.contracts';
import { detectElementSurfaceTheme } from '../../shared/lib/color/luminance';
import { shiftDiagnosticsAfterEdit } from '../../shared/lib/text/diffShift';
import type { IEditableTargetAdapter } from '../adapters/IEditableTargetAdapter';
import { createTargetAdapter } from '../adapters/TargetAdapterFactory';
import {
  shouldAnalyzeText,
  type EditableKind
} from '../eligibility/FieldEligibilityClassifier';
import { computeAncestorClipRect } from '../geometry/AncestorClipCalculator';
import { GeometrySyncController } from '../geometry/GeometrySyncController';
import { HitTestIndex } from '../geometry/HitTestIndex';
import { CorrectionPopover } from '../ui/CorrectionPopover';
import { FieldStatusPill } from '../ui/FieldStatusPill';
import { ShadowHostManager } from '../ui/ShadowHostManager';
import { UnderlineLayer } from '../ui/UnderlineLayer';
import {
  AdaptiveDebouncer,
  computeAdaptiveDelayMs,
  isSentenceBoundaryInput
} from './AdaptiveDebouncer';

export interface WritingSessionHooks {
  readonly hostname: string;
  readonly onMuteFieldSession: () => void;
  readonly onMuteFieldPersistent: () => void;
  readonly onDisableSite: () => void;
}

export class WritingSession {
  readonly element: HTMLElement;

  private readonly sessionKey = `sess-${crypto.randomUUID()}`;
  private readonly shadowHost: ShadowHostManager;
  private readonly adapter: IEditableTargetAdapter;
  private readonly underlineLayer: UnderlineLayer;
  private readonly hitTestIndex = new HitTestIndex();
  private readonly popover: CorrectionPopover;
  private readonly statusPill: FieldStatusPill;
  private readonly geometrySync: GeometrySyncController;
  private readonly debouncer = new AdaptiveDebouncer();
  private readonly systemColorMedia: MediaQueryList | null;

  private preferences: PeroPreferences;
  private diagnostics: ReadonlyArray<PresentedDiagnostic> = [];
  private lastKnownText = '';
  private sequence = 0;
  private isComposing = false;
  private isDestroyed = false;

  private readonly sessionIgnoredWords = new Set<string>();
  private readonly sessionDismissedKeys = new Set<string>();
  private originalSpellcheckAttr: string | null = null;
  private suppressedSpellcheck = false;

  constructor(
    element: HTMLElement,
    kind: EditableKind,
    preferences: PeroPreferences,
    hooks: WritingSessionHooks
  ) {
    this.element = element;
    this.preferences = preferences;
    this.shadowHost = ShadowHostManager.getInstance();
    this.adapter = createTargetAdapter(element, kind, this.shadowHost.mirrorRoot);
    this.underlineLayer = new UnderlineLayer(this.shadowHost.underlinesRoot);
    this.underlineLayer.setColorMode(preferences.underlineColorMode);

    this.popover = new CorrectionPopover(this.shadowHost.popoverRoot, element, {
      onApplyFix: (diag, fix) => this.applyFix(diag, fix),
      onAddToDictionary: (word) => this.handleAddWordToDictionary(word),
      onIgnoreSession: (diag) => this.handleIgnoreSession(diag),
      onDisableRule: (ruleId) => this.handleDisableRule(ruleId),
      onActiveChanged: (id) => this.underlineLayer.setActiveDiagnosticId(id),
      onReturnFocusToEditor: () => this.element.focus()
    });

    this.statusPill = new FieldStatusPill(this.shadowHost.statusPillRoot, {
      hostname: hooks.hostname,
      onStepIssue: (dir) => this.stepToIssue(dir),
      onMuteFieldSession: hooks.onMuteFieldSession,
      onMuteFieldPersistent: hooks.onMuteFieldPersistent,
      onDisableSite: hooks.onDisableSite,
      onOpenSettings: () => {
        const url = chrome.runtime.getURL('src/app/index.html#/settings?tab=rules');
        window.open(url, '_blank', 'noopener');
      }
    });
    this.statusPill.setEnabled(preferences.showFieldStatusPill);

    this.geometrySync = new GeometrySyncController(
      element,
      () => this.syncGeometryAndRender(),
      () => this.syncShadowTheme()
    );

    this.systemColorMedia =
      typeof window.matchMedia === 'function'
        ? window.matchMedia('(prefers-color-scheme: dark)')
        : null;

    this.syncShadowTheme();
    this.applyNativeSpellcheckPolicy();
    this.bindEvents();

    this.lastKnownText = this.adapter.getText();
    this.runImmediateCheck();
  }

  getErrorCount(): number {
    return this.diagnostics.length;
  }

  updatePreferences(next: PeroPreferences): void {
    this.preferences = next;
    this.underlineLayer.setColorMode(next.underlineColorMode);
    this.statusPill.setEnabled(next.showFieldStatusPill);
    this.syncShadowTheme();
    this.applyNativeSpellcheckPolicy();
    this.syncGeometryAndRender();
  }

  triggerRecheck(): void {
    if (this.isDestroyed) return;
    this.runImmediateCheck();
  }

  destroy(): void {
    if (this.isDestroyed) return;
    this.isDestroyed = true;

    this.debouncer.cancel();
    this.unbindEvents();
    this.restoreNativeSpellcheck();

    this.geometrySync.destroy();
    this.popover.destroy();
    this.statusPill.destroy();
    this.underlineLayer.destroy();
    this.adapter.destroy();
    this.hitTestIndex.clear();
  }

  private bindEvents(): void {
    this.element.addEventListener('input', this.handleInput);
    this.element.addEventListener('click', this.handleClick);
    this.element.addEventListener('keydown', this.handleKeyDown);
    this.element.addEventListener('compositionstart', this.handleCompositionStart);
    this.element.addEventListener('compositionend', this.handleCompositionEnd);
    document.addEventListener('pointermove', this.handleDocumentPointerMove, { passive: true });
    document.addEventListener('pointerdown', this.handleDocumentPointerDown, true);
    this.systemColorMedia?.addEventListener('change', this.handleSystemColorChange);
  }

  private unbindEvents(): void {
    this.element.removeEventListener('input', this.handleInput);
    this.element.removeEventListener('click', this.handleClick);
    this.element.removeEventListener('keydown', this.handleKeyDown);
    this.element.removeEventListener('compositionstart', this.handleCompositionStart);
    this.element.removeEventListener('compositionend', this.handleCompositionEnd);
    document.removeEventListener('pointermove', this.handleDocumentPointerMove);
    document.removeEventListener('pointerdown', this.handleDocumentPointerDown, true);
    this.systemColorMedia?.removeEventListener('change', this.handleSystemColorChange);
  }

  private handleSystemColorChange = (): void => {
    this.syncShadowTheme();
  };

  private handleCompositionStart = (): void => {
    this.isComposing = true;
    this.debouncer.cancel();
    this.popover.dismiss();
  };

  private handleCompositionEnd = (): void => {
    this.isComposing = false;
    this.handleInput(new Event('input'));
  };

  private handleInput = (event: Event): void => {
    if (this.isDestroyed || this.isComposing) return;

    this.popover.dismiss();
    const nextText = this.adapter.getText();

    // Optimistic anti-flicker span shifting (Fixes P-04)
    if (this.diagnostics.length > 0 && nextText !== this.lastKnownText) {
      this.diagnostics = shiftDiagnosticsAfterEdit(this.lastKnownText, nextText, this.diagnostics);
      this.statusPill.setDiagnostics(this.diagnostics);
      this.syncGeometryAndRender();
    }
    this.lastKnownText = nextText;

    const inputEvent = event as InputEvent;
    const isBoundary = isSentenceBoundaryInput(inputEvent.data, inputEvent.inputType);
    const delayMs = computeAdaptiveDelayMs(nextText.length, isBoundary);

    this.debouncer.schedule(delayMs, () => {
      void this.executeAnalysis();
    });
  };

  private handleClick = (): void => {
    this.statusPill.closeMenu();

    // Do not pop open the correction card if the user just finished dragging a text selection
    if (!this.adapter.isSelectionCollapsed()) {
      return;
    }

    const caret = this.adapter.getCaretOffset();
    if (caret === null) return;

    const hit = this.hitTestIndex.findAtCaret(caret);
    if (hit) {
      this.popover.openPinned(hit);
    } else {
      this.popover.dismiss();
    }
  };

  private handleKeyDown = (event: KeyboardEvent): void => {
    if (event.key === 'Escape') {
      if (this.popover.isOpen()) {
        event.preventDefault();
        this.popover.dismiss();
      }
      this.statusPill.closeMenu();
      return;
    }

    if (event.altKey && event.key === 'Enter') {
      const caret = this.adapter.getCaretOffset();
      if (caret === null) return;
      const hit = this.hitTestIndex.findAtCaret(caret);
      if (hit) {
        event.preventDefault();
        this.popover.openKeyboard(hit);
      }
    }
  };

  private handleDocumentPointerMove = (event: PointerEvent): void => {
    if (this.preferences.popoverTrigger !== 'hover-and-click' || this.diagnostics.length === 0) {
      return;
    }

    // If the pointer is currently inside the open popover card, never let an underline beneath it hijack hover
    if (this.popover.isPointerInside() || this.popover.containsPoint(event.clientX, event.clientY)) {
      return;
    }

    const hit = this.hitTestIndex.hitTestPoint(event.clientX, event.clientY, 3, 6);
    if (hit) {
      this.popover.handleUnderlineHover(hit);
    } else {
      this.popover.handlePointerMovedOutsideUnderlines(event.clientX, event.clientY);
    }
  };

  private handleDocumentPointerDown = (event: PointerEvent): void => {
    if (this.shadowHost.containsEvent(event)) {
      return;
    }

    const path = typeof event.composedPath === 'function' ? event.composedPath() : [];
    if (path.includes(this.element)) {
      return;
    }

    this.popover.dismiss();
    this.statusPill.closeMenu();
  };

  private runImmediateCheck(): void {
    this.debouncer.cancel();
    void this.executeAnalysis();
  }

  private async executeAnalysis(): Promise<void> {
    if (this.isDestroyed || this.isComposing) return;

    const fullText = this.adapter.getText();
    this.lastKnownText = fullText;

    if (!shouldAnalyzeText(fullText)) {
      this.diagnostics = [];
      this.statusPill.setDiagnostics([]);
      this.underlineLayer.clear();
      this.hitTestIndex.clear();
      this.popover.dismiss();
      return;
    }

    const { sliceText, sliceOffset } = this.extractWindowForLargeDocument(fullText);

    this.sequence++;
    const currentSeq = this.sequence;
    this.statusPill.setChecking();

    const response = await EngineClient.analyzeText(sliceText, {
      sessionIgnoredWords: Array.from(this.sessionIgnoredWords),
      sessionKey: this.sessionKey,
      sequence: currentSeq
    });

    if (this.isDestroyed || currentSeq !== this.sequence || response.superseded) {
      return;
    }

    if (!response.isSuccess) {
      this.statusPill.setDiagnostics(this.diagnostics);
      return;
    }

    const hydrated = response.diagnostics
      .map((raw) => {
        const offsetAdjusted =
          sliceOffset === 0
            ? raw
            : {
                ...raw,
                span: { start: raw.span.start + sliceOffset, length: raw.span.length },
                fixes: raw.fixes.map((fix) => ({
                  ...fix,
                  edits: fix.edits.map((edit) => ({
                    ...edit,
                    span: { start: edit.span.start + sliceOffset, length: edit.span.length }
                  }))
                }))
              };
        return IssuePresenter.hydrate(offsetAdjusted);
      })
      .filter((diag) => !this.sessionDismissedKeys.has(this.buildDismissKey(diag)));

    this.diagnostics = hydrated;
    this.statusPill.setDiagnostics(hydrated);
    this.syncGeometryAndRender();
  }

  private extractWindowForLargeDocument(text: string): {
    readonly sliceText: string;
    readonly sliceOffset: number;
  } {
    const limit = ENGINE_LIMITS.MaxViewportWindowChars;
    if (text.length <= limit) {
      return { sliceText: text, sliceOffset: 0 };
    }

    const caret = this.adapter.getCaretOffset() ?? 0;
    const half = Math.floor(limit / 2);
    let start = Math.max(0, caret - half);
    let end = Math.min(text.length, start + limit);

    if (start > 0) {
      const nl = text.indexOf('\n', start);
      if (nl >= 0 && nl < caret) {
        start = nl + 1;
      }
    }
    if (end < text.length) {
      const nl = text.lastIndexOf('\n', end);
      if (nl > caret) {
        end = nl;
      }
    }

    return {
      sliceText: text.slice(start, end),
      sliceOffset: start
    };
  }

  private syncGeometryAndRender(): void {
    if (this.isDestroyed || !this.element.isConnected) return;

    this.adapter.syncStyleMetrics();
    const clipRect = computeAncestorClipRect(this.element);

    this.statusPill.syncPosition(clipRect);

    if (this.diagnostics.length === 0) {
      this.hitTestIndex.clear();
      this.underlineLayer.clear();
      this.popover.dismiss();
      return;
    }

    const measured = this.adapter.measureDiagnostics(this.diagnostics, clipRect);
    this.hitTestIndex.update(measured);
    this.underlineLayer.render(measured, clipRect);

    const activeId = this.popover.getActiveDiagnosticId();
    if (activeId) {
      this.popover.syncMeasuredAnchor(this.hitTestIndex.getById(activeId));
    }
  }

  private applyFix(diagnostic: PresentedDiagnostic, fix: PresentedFix): void {
    const before = this.adapter.getText();
    const ok = this.adapter.applyFix(diagnostic, fix);
    if (!ok) {
      this.runImmediateCheck();
      return;
    }

    const after = this.adapter.getText();
    this.diagnostics = shiftDiagnosticsAfterEdit(before, after, this.diagnostics);
    this.lastKnownText = after;
    this.statusPill.setDiagnostics(this.diagnostics);
    this.syncGeometryAndRender();

    this.debouncer.schedule(140, () => {
      void this.executeAnalysis();
    });
  }

  private async handleAddWordToDictionary(word: string): Promise<void> {
    await EngineClient.addWordToUserLexicon(word);
    if (!this.isDestroyed) {
      this.runImmediateCheck();
    }
  }

  private handleIgnoreSession(diagnostic: PresentedDiagnostic): void {
    if (diagnostic.category === 'Spelling' && diagnostic.originalText.trim().length > 0) {
      this.sessionIgnoredWords.add(diagnostic.originalText.trim().toLowerCase());
    } else {
      this.sessionDismissedKeys.add(this.buildDismissKey(diagnostic));
    }

    this.diagnostics = this.diagnostics.filter((d) => {
      if (diagnostic.category === 'Spelling') {
        return d.originalText.trim().toLowerCase() !== diagnostic.originalText.trim().toLowerCase();
      }
      return this.buildDismissKey(d) !== this.buildDismissKey(diagnostic);
    });

    this.statusPill.setDiagnostics(this.diagnostics);
    this.syncGeometryAndRender();
  }

  private async handleDisableRule(ruleId: string): Promise<void> {
    const profile = await storageRepository.getRuleProfile();
    if (!profile.disabledRules.includes(ruleId)) {
      await storageRepository.updateRuleProfile({
        disabledRules: [...profile.disabledRules, ruleId]
      });
    }
    if (!this.isDestroyed) {
      this.runImmediateCheck();
    }
  }

  private stepToIssue(direction: 1 | -1): void {
    const all = this.hitTestIndex.getAll();
    if (all.length === 0) return;

    const currentId = this.popover.getActiveDiagnosticId();
    const currentIdx = currentId ? all.findIndex((item) => item.id === currentId) : -1;
    const nextIdx =
      currentIdx < 0
        ? direction > 0
          ? 0
          : all.length - 1
        : (currentIdx + direction + all.length) % all.length;

    const target = all[nextIdx];
    if (!target) return;

    this.adapter.setCaretOffset(target.diagnostic.span.start);
    this.popover.openPinned(target);
  }

  private syncShadowTheme(): void {
    switch (this.preferences.popoverTheme) {
      case 'light':
        this.shadowHost.setTheme('light');
        break;
      case 'dark':
        this.shadowHost.setTheme('dark');
        break;
      case 'auto-page':
        this.shadowHost.setTheme(detectElementSurfaceTheme(this.element));
        break;
      case 'match-pero':
      default:
        this.shadowHost.setTheme(resolveThemeMode(this.preferences.theme));
        break;
    }
  }

  private applyNativeSpellcheckPolicy(): void {
    if (this.preferences.suppressNativeSpellcheck) {
      if (!this.suppressedSpellcheck) {
        this.originalSpellcheckAttr = this.element.getAttribute('spellcheck');
        this.element.setAttribute('spellcheck', 'false');
        this.suppressedSpellcheck = true;
      }
    } else if (this.suppressedSpellcheck) {
      this.restoreNativeSpellcheck();
    }
  }

  private restoreNativeSpellcheck(): void {
    if (!this.suppressedSpellcheck) return;
    if (this.originalSpellcheckAttr === null) {
      this.element.removeAttribute('spellcheck');
    } else {
      this.element.setAttribute('spellcheck', this.originalSpellcheckAttr);
    }
    this.suppressedSpellcheck = false;
  }

  private buildDismissKey(diagnostic: PresentedDiagnostic): string {
    return `${diagnostic.ruleId}::${diagnostic.originalText}`;
  }
}
