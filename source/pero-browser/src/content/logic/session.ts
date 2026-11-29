import { IssuePresenter } from '../../core/i18n/IssuePresenter';
import { HydratedDiagnostic, HydratedFix } from '../../shared/contracts';
import { Overlay } from '../ui/overlay';
import { Tooltip } from '../ui/tooltip';
import { Bridge } from './bridge';
import { applyEditsToText, matchesDiagnosticOriginal } from './editApplier';

const SESSION_CONFIG = {
  DebounceDelayMs: 750
} as const;

interface ScrollState {
  readonly top: number;
  readonly left: number;
}

export class InputSession {
  private readonly element: HTMLInputElement | HTMLTextAreaElement;
  private readonly overlay: Overlay;

  private debounceTimer: ReturnType<typeof setTimeout> | null = null;
  private currentVersion = 0;
  private errors: ReadonlyArray<HydratedDiagnostic> = [];
  private isDestroyed = false;

  constructor(element: HTMLInputElement | HTMLTextAreaElement) {
    this.element = element;
    this.overlay = new Overlay(element);
    this.bindEvents();
    this.runImmediateCheck();
  }

  destroy(): void {
    this.isDestroyed = true;
    this.unbindEvents();
    this.clearPendingTasks();
    this.overlay.destroy();
    Tooltip.getInstance().hide();
  }

  private bindEvents(): void {
    this.element.addEventListener('input', this.handleInput);
    this.element.addEventListener('scroll', this.handleScroll);
    this.element.addEventListener('click', this.handleClick);
    this.element.addEventListener('keydown', this.handleKeyDown);
  }

  private unbindEvents(): void {
    this.element.removeEventListener('input', this.handleInput);
    this.element.removeEventListener('scroll', this.handleScroll);
    this.element.removeEventListener('click', this.handleClick);
    this.element.removeEventListener('keydown', this.handleKeyDown);
  }

  private handleKeyDown = (event: Event): void => {
    const keyEvent = event as KeyboardEvent;
    if (keyEvent.key === 'Escape') {
      Tooltip.getInstance().hide();
    }
  };

  private handleInput = (): void => {
    Tooltip.getInstance().hide();
    this.clearErrorsVisually();
    this.scheduleCheck();
  };

  private handleScroll = (): void => {
    Tooltip.getInstance().hide();
    this.overlay.syncScroll();
  };

  private handleClick = (event: Event): void => {
    const caretPosition = this.element.selectionStart;
    if (caretPosition === null) return;

    const activeError = this.errors.find(d => {
      const start = d.span.start;
      const end = start + d.span.length;
      return caretPosition >= start && caretPosition <= end;
    });

    if (activeError) {
      this.displayTooltipForError(event, activeError);
      return;
    }

    Tooltip.getInstance().hide();
  };

  private displayTooltipForError(event: Event, diagnostic: HydratedDiagnostic): void {
    const errorId = Overlay.buildErrorId(diagnostic);
    const targetElement = this.overlay.getElementByErrorId(errorId);

    if (targetElement) {
      event.stopPropagation();
      Tooltip.getInstance().show(
        targetElement,
        this.element,
        diagnostic,
        errorId,
        (fix) => this.applyFix(diagnostic, fix),
        (word) => this.handleAddWordToDictionary(word)
      );
    }
  }

  private clearErrorsVisually(): void {
    this.errors = [];
    this.overlay.clear();
  }

  private scheduleCheck(): void {
    this.clearPendingTasks();
    this.debounceTimer = setTimeout(() => this.executeAnalysis(), SESSION_CONFIG.DebounceDelayMs);
  }

  private runImmediateCheck(): void {
    this.clearPendingTasks();
    this.executeAnalysis();
  }

  private clearPendingTasks(): void {
    if (this.debounceTimer) {
      clearTimeout(this.debounceTimer);
      this.debounceTimer = null;
    }
  }

  private async executeAnalysis(): Promise<void> {
    if (this.isDestroyed) return;

    const text = this.element.value;
    if (!text.trim()) {
      this.updateErrors(text, []);
      return;
    }

    this.currentVersion++;
    const requestVersion = this.currentVersion;

    const response = await Bridge.checkText(text);

    if (this.isDestroyed || requestVersion !== this.currentVersion) {
      return;
    }

    if (response.isSuccess) {
      const hydratedDiagnostics = response.diagnostics.map(IssuePresenter.hydrate);
      this.updateErrors(text, hydratedDiagnostics);
    }
  }

  private updateErrors(text: string, errors: ReadonlyArray<HydratedDiagnostic>): void {
    this.errors = errors;
    this.overlay.renderErrors(text, this.errors);
  }

  private applyFix(diagnostic: HydratedDiagnostic, fix: HydratedFix): void {
    const originalText = this.element.value;
    if (!matchesDiagnosticOriginal(originalText, diagnostic)) {
      this.runImmediateCheck();
      return;
    }

    const editOutcome = applyEditsToText(originalText, fix.edits);
    if (!editOutcome.ok) {
      this.runImmediateCheck();
      return;
    }

    const scrollState = this.captureScrollState();

    for (const edit of editOutcome.sortedEdits) {
      const editStart = edit.span.start;
      const editEnd = editStart + edit.span.length;
      this.replaceText(editStart, editEnd, edit.replacementText);
    }

    this.restoreScrollState(scrollState);
    this.runImmediateCheck();
  }

  private async handleAddWordToDictionary(word: string): Promise<void> {
    await Bridge.addWordToUserLexicon(word);
    if (!this.isDestroyed) {
      this.runImmediateCheck();
    }
  }

  private replaceText(start: number, end: number, replacement: string): void {
    this.element.focus();
    this.element.setSelectionRange(start, end);

    const success = document.execCommand('insertText', false, replacement);
    if (!success) {
      this.element.setRangeText(replacement, start, end, 'end');
      this.element.dispatchEvent(new Event('input', { bubbles: true }));
    }
  }

  private captureScrollState(): ScrollState {
    return {
      top: this.element.scrollTop,
      left: this.element.scrollLeft
    };
  }

  private restoreScrollState(state: ScrollState): void {
    this.element.scrollTop = state.top;
    this.element.scrollLeft = state.left;
    this.overlay.syncScroll();
  }
}
