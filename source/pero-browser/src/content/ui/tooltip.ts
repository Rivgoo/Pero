import { computePosition, flip, offset, shift } from '@floating-ui/dom';
import { IssuePresenter } from '../../core/i18n/IssuePresenter';
import { HydratedDiagnostic, HydratedFix } from '../../shared/contracts';

const TooltipConfig = {
  Offset: 6,
  ShiftPadding: 10
} as const;

const TooltipClasses = {
  Container: 'pero-tooltip',
  Header: 'pero-tooltip__header',
  Brand: 'pero-tooltip__brand',
  InfoBtn: 'pero-tooltip__info-btn',
  InfoBtnActive: 'pero-tooltip__info-btn--active',
  Title: 'pero-tooltip__title',
  Reason: 'pero-tooltip__reason',
  ReasonVisible: 'pero-tooltip__reason--visible',
  Suggestions: 'pero-tooltip__suggestions',
  SuggestionPill: 'pero-tooltip__suggestion',
  DeletePill: 'pero-tooltip__suggestion--delete',
  Actions: 'pero-tooltip__actions',
  LexiconBtn: 'pero-tooltip__lexicon-btn'
} as const;

export class Tooltip {
  private static instance: Tooltip;

  private readonly element: HTMLElement;
  private onFixCallback: ((fix: HydratedFix) => void) | null = null;
  private onAddToLexiconCallback: ((word: string) => void) | null = null;
  private currentTarget: HTMLElement | null = null;
  private activeContextElement: HTMLElement | null = null;
  private activeErrorId: string | null = null;

  private constructor() {
    this.element = this.createContainer();
    document.addEventListener('mousedown', this.handleOutsideClick, true);
  }

  static getInstance(): Tooltip {
    if (!Tooltip.instance) {
      Tooltip.instance = new Tooltip();
    }
    return Tooltip.instance;
  }

  show(
    target: HTMLElement,
    contextElement: HTMLElement,
    diagnostic: HydratedDiagnostic,
    uniqueId: string,
    onFix: (fix: HydratedFix) => void,
    onAddToLexicon?: (word: string) => void
  ): void {
    if (this.isVisible() && this.activeErrorId === uniqueId) return;

    this.activeErrorId = uniqueId;
    this.currentTarget = target;
    this.activeContextElement = contextElement;
    this.onFixCallback = onFix;
    this.onAddToLexiconCallback = onAddToLexicon ?? null;

    this.render(diagnostic);
    this.element.style.display = 'flex';
    this.updatePosition();
  }

  hide(): void {
    this.element.style.display = 'none';
    this.activeErrorId = null;
    this.currentTarget = null;
    this.activeContextElement = null;
    this.onFixCallback = null;
    this.onAddToLexiconCallback = null;
  }

  private createContainer(): HTMLElement {
    const el = document.createElement('div');
    el.className = TooltipClasses.Container;
    el.style.display = 'none';
    document.body.appendChild(el);
    return el;
  }

  private isVisible(): boolean {
    return this.element.style.display !== 'none';
  }

  private handleOutsideClick = (event: MouseEvent): void => {
    const targetNode = event.target as Node;
    if (this.element.contains(targetNode)) return;
    if (this.activeContextElement?.contains(targetNode)) return;
    if (this.isVisible()) this.hide();
  };

  private render(diagnostic: HydratedDiagnostic): void {
    this.element.innerHTML = '';

    const reasonBox = this.createReasonBox(diagnostic.description);
    const header = this.createHeader(reasonBox, diagnostic);
    const title = this.createTitle(diagnostic.title);

    this.element.appendChild(header);
    this.element.appendChild(title);
    this.element.appendChild(reasonBox);

    if (diagnostic.hydratedFixes.length > 0) {
      this.element.appendChild(this.createSuggestionsList(diagnostic.hydratedFixes));
    }

    if (this.canAddWordToDictionary(diagnostic) && this.onAddToLexiconCallback) {
      this.element.appendChild(this.createLexiconAction(diagnostic.originalText.trim()));
    }
  }

  private canAddWordToDictionary(diagnostic: HydratedDiagnostic): boolean {
    return (
      diagnostic.category === 'Spelling' &&
      diagnostic.originalText.trim().length > 0
    );
  }

  private createHeader(reasonBox: HTMLElement, diagnostic: HydratedDiagnostic): HTMLElement {
    const header = document.createElement('div');
    header.className = TooltipClasses.Header;

    const brand = document.createElement('div');
    brand.className = TooltipClasses.Brand;
    brand.textContent = `Pero 🪶 · ${IssuePresenter.getCategoryLabel(diagnostic.category)}`;

    const infoBtn = document.createElement('div');
    infoBtn.className = TooltipClasses.InfoBtn;
    infoBtn.textContent = 'i';

    infoBtn.onclick = (event) => {
      event.stopPropagation();
      const isVisible = reasonBox.classList.toggle(TooltipClasses.ReasonVisible);
      infoBtn.classList.toggle(TooltipClasses.InfoBtnActive, isVisible);
      this.updatePosition();
    };

    header.appendChild(brand);
    header.appendChild(infoBtn);
    return header;
  }

  private createTitle(titleText: string): HTMLElement {
    const titleEl = document.createElement('div');
    titleEl.className = TooltipClasses.Title;
    titleEl.textContent = titleText;
    return titleEl;
  }

  private createReasonBox(description: string): HTMLElement {
    const reasonBox = document.createElement('div');
    reasonBox.className = TooltipClasses.Reason;
    reasonBox.textContent = description;
    return reasonBox;
  }

  private createSuggestionsList(fixes: ReadonlyArray<HydratedFix>): HTMLElement {
    const list = document.createElement('div');
    list.className = TooltipClasses.Suggestions;

    for (const fix of fixes) {
      const pill = document.createElement('div');
      pill.className = fix.kind === 'Delete'
        ? `${TooltipClasses.SuggestionPill} ${TooltipClasses.DeletePill}`
        : TooltipClasses.SuggestionPill;

      pill.textContent = fix.label;
      pill.onclick = (event) => {
        event.stopPropagation();
        this.onFixCallback?.(fix);
        this.hide();
      };
      list.appendChild(pill);
    }

    return list;
  }

  private createLexiconAction(word: string): HTMLElement {
    const actions = document.createElement('div');
    actions.className = TooltipClasses.Actions;

    const button = document.createElement('button');
    button.type = 'button';
    button.className = TooltipClasses.LexiconBtn;
    button.textContent = IssuePresenter.getAddToDictionaryLabel(word);
    button.onclick = (event) => {
      event.stopPropagation();
      this.onAddToLexiconCallback?.(word);
      this.hide();
    };

    actions.appendChild(button);
    return actions;
  }

  private async updatePosition(): Promise<void> {
    if (!this.currentTarget) return;

    const { x, y } = await computePosition(this.currentTarget, this.element, {
      placement: 'top-start',
      middleware: [
        offset(TooltipConfig.Offset),
        flip(),
        shift({ padding: TooltipConfig.ShiftPadding })
      ]
    });

    Object.assign(this.element.style, { left: `${x}px`, top: `${y}px` });
  }
}
