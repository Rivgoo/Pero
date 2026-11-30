import { IssuePresenter } from '../../core/i18n/IssuePresenter';
import { EngineClient } from '../../core/services/EngineClient';
import { storageRepository } from '../../core/services/StorageRepository';
import { resolveThemeMode } from '../../core/services/ThemeService';
import { ENGINE_LIMITS } from '../../shared/config/constants';
import type {
  Diagnostic,
  IncrementalAnalyzeResponse,
  PresentedDiagnostic,
  PresentedFix,
  ViewportHint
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
import { DeltaSyncCoordinator, type PreparedSyncPayload } from './DeltaSyncCoordinator';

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
  private readonly deltaSync = new DeltaSyncCoordinator();
  private readonly systemColorMedia: MediaQueryList | null;

  private preferences: PeroPreferences;
  private diagnostics: ReadonlyArray<PresentedDiagnostic> = [];
  private lastKnownText = '';
  private continueTimer: number | null = null;
  private layoutMetricsDirty = true;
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
      () => this.syncShadowTheme(),
      () => {
        this.layoutMetricsDirty = true;
      }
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
    this.cancelContinuationTimer();
    this.deltaSync.bumpSequence();
    this.deltaSync.reset();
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
    this.cancelContinuationTimer();
    this.deltaSync.bumpSequence();
    this.popover.dismiss();
  };

  private handleCompositionEnd = (): void => {
    this.isComposing = false;
    this.handleInput(new Event('input'));
  };

  private handleInput = (event: Event): void => {
    if (this.isDestroyed || this.isComposing) return;

    this.cancelContinuationTimer();
    this.deltaSync.bumpSequence();
    this.popover.dismiss();
    const nextText = this.adapter.getText();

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
    this.cancelContinuationTimer();
    void this.executeAnalysis();
  }

  private async executeAnalysis(): Promise<void> {
    if (this.isDestroyed || this.isComposing) return;

    this.cancelContinuationTimer();
    const rawText = this.adapter.getText();
    const boundedText =
      rawText.length > ENGINE_LIMITS.MaxDocumentChars
        ? rawText.slice(0, ENGINE_LIMITS.MaxDocumentChars)
        : rawText;

    this.lastKnownText = boundedText;

    if (!shouldAnalyzeText(boundedText)) {
      this.deltaSync.bumpSequence();
      this.deltaSync.reset();
      this.diagnostics = [];
      this.statusPill.setDiagnostics([]);
      this.underlineLayer.clear();
      this.hitTestIndex.clear();
      this.popover.dismiss();
      return;
    }

    const currentSeq = this.deltaSync.bumpSequence();
    this.statusPill.setChecking();

    let payload = this.deltaSync.prepareRequest(boundedText);
    let response = await this.dispatchIncremental(payload, currentSeq);

    if (this.isDestroyed || !this.deltaSync.isCurrentSequence(currentSeq) || response.superseded) {
      return;
    }

    // Self-healing resync if offscreen worker restarted after idle or version drifted
    if (response.isSuccess && response.resyncRequired) {
      this.deltaSync.acknowledgeResponse(boundedText, response.appliedVersion, true);
      payload = this.deltaSync.prepareRequest(boundedText, true);
      response = await this.dispatchIncremental(payload, currentSeq);

      if (this.isDestroyed || !this.deltaSync.isCurrentSequence(currentSeq) || response.superseded) {
        return;
      }
    }

    this.applyIncrementalResponse(boundedText, response, currentSeq);
  }

  private async continueIncrementalAnalysis(expectedSequence: number): Promise<void> {
    if (this.isDestroyed || this.isComposing || !this.deltaSync.isCurrentSequence(expectedSequence)) {
      return;
    }

    const contPayload = this.deltaSync.prepareContinue();
    if (!contPayload) {
      return;
    }

    const ackedTextSnapshot = this.deltaSync.getAckedText();
    const response = await this.dispatchIncremental(contPayload, expectedSequence);
    if (this.isDestroyed || !this.deltaSync.isCurrentSequence(expectedSequence) || response.superseded) {
      return;
    }

    if (response.isSuccess && response.resyncRequired) {
      void this.executeAnalysis();
      return;
    }

    this.applyIncrementalResponse(ackedTextSnapshot, response, expectedSequence);
  }

  private async dispatchIncremental(
    payload: PreparedSyncPayload,
    sequence: number
  ): Promise<IncrementalAnalyzeResponse> {
    return EngineClient.analyzeIncremental({
      sessionKey: this.sessionKey,
      baseVersion: payload.baseVersion,
      targetVersion: payload.targetVersion,
      mode: payload.mode,
      fullText: payload.fullText,
      edit: payload.edit,
      expectedRawLength: payload.expectedRawLength,
      expectedFnv1a32: payload.expectedFnv1a32,
      viewport: this.buildViewportHint(),
      timeBudgetMs: ENGINE_LIMITS.IncrementalTimeBudgetMs,
      sessionIgnoredWords: Array.from(this.sessionIgnoredWords),
      sequence
    });
  }

  private applyIncrementalResponse(
    textSnapshot: string,
    response: IncrementalAnalyzeResponse,
    currentSeq: number
  ): void {
    if (!response.isSuccess) {
      this.statusPill.setDiagnostics(this.diagnostics);
      return;
    }

    this.deltaSync.acknowledgeResponse(textSnapshot, response.appliedVersion, response.resyncRequired);

    const hydrated = this.hydrateDiagnostics(response.diagnostics);
    this.diagnostics = hydrated;
    this.syncGeometryAndRender();

    if (response.isComplete) {
      this.statusPill.setDiagnostics(hydrated);
    } else {
      this.statusPill.setChecking();
      this.continueTimer = window.setTimeout(() => {
        this.continueTimer = null;
        void this.continueIncrementalAnalysis(currentSeq);
      }, 0);
    }
  }

  private hydrateDiagnostics(rawDiagnostics: ReadonlyArray<Diagnostic>): ReadonlyArray<PresentedDiagnostic> {
    return rawDiagnostics
      .map((raw) => IssuePresenter.hydrate(raw))
      .filter((diag) => !this.sessionDismissedKeys.has(this.buildDismissKey(diag)));
  }

  private buildViewportHint(): ViewportHint {
    const caret = Math.max(0, this.adapter.getCaretOffset() ?? 0);
    const clipRect = computeAncestorClipRect(this.element);
    const range = this.adapter.estimateVisibleTextRange?.(clipRect);

    if (range) {
      return {
        caretOffset: caret,
        visibleStartOffset: range.start,
        visibleEndOffset: range.end
      };
    }

    return {
      caretOffset: caret,
      visibleStartOffset: Math.max(0, caret - 2_000),
      visibleEndOffset: caret + 2_000
    };
  }

  private syncGeometryAndRender(): void {
    if (this.isDestroyed || !this.element.isConnected) return;

    if (this.layoutMetricsDirty) {
      this.adapter.syncStyleMetrics();
      this.layoutMetricsDirty = false;
    }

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
    this.cancelContinuationTimer();
    this.deltaSync.bumpSequence();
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

  private cancelContinuationTimer(): void {
    if (this.continueTimer !== null) {
      window.clearTimeout(this.continueTimer);
      this.continueTimer = null;
    }
  }

  private buildDismissKey(diagnostic: PresentedDiagnostic): string {
    return `${diagnostic.ruleId}::${diagnostic.originalText}`;
  }
}
