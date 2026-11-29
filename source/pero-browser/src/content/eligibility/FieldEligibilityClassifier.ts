import type { AutoExcludeConfig } from '../../shared/contracts/storage.contracts';
import {
  BLOCKED_AUTOCOMPLETE_TOKENS,
  BLOCKED_INPUT_TYPES,
  BLOCKED_INPUTMODES,
  CODE_EDITOR_ANCESTOR_SELECTOR,
  isContactOrIdentifierToken,
  isCredentialToken,
  MONOSPACE_FONT_REGEX,
  SPECIALIZED_WIDGET_SELECTOR,
  TECHNICAL_AND_QUERY_TOKENS,
  tokenizeMetadata
} from './SensitivePatterns';

export type EditableKind = 'textarea' | 'input' | 'contenteditable';

export interface FieldDescriptor {
  readonly kind: EditableKind;
  readonly inputType: string;
  readonly readOnly: boolean;
  readonly disabled: boolean;
  readonly optOutAttribute: boolean;
  readonly spellcheckAttr: string | null;
  readonly autocomplete: string;
  readonly inputMode: string;
  readonly hasPattern: boolean;
  readonly maxLength: number;
  readonly role: string;
  readonly insideCodeEditor: boolean;
  readonly insideSpecializedWidget: boolean;
  readonly width: number;
  readonly height: number;
  readonly visible: boolean;
  readonly fontFamily: string;
  readonly id: string;
  readonly name: string;
  readonly placeholder: string;
  readonly ariaLabel: string;
  readonly dataTestId: string;
  readonly labelText: string;
}

export type EligibilityDecision =
  | { readonly eligible: true; readonly kind: EditableKind }
  | { readonly eligible: false; readonly reason: string };

const VETO_SCORE_THRESHOLD = 0.8;
const PROSE_BODY_TOKENS = new Set([
  'body',
  'message',
  'text',
  'content',
  'comment',
  'description',
  'note',
  'notes',
  'reply',
  'post',
  'article',
  'bio',
  'about',
  'текст',
  'повідомлення',
  'коментар',
  'опис',
  'нотатка',
  'відповідь'
]);

const PURE_NON_WORD_REGEX = /^[\d\s\p{P}\p{S}]+$/u;
const STANDALONE_TECHNICAL_TOKEN_REGEX =
  /^(?:https?:\/\/\S+|[^\s@]+@[^\s@]+\.[^\s@]+|[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+|[A-Za-z0-9+/=_-]{28,})$/i;

export function classifyFieldDescriptor(
  desc: FieldDescriptor,
  config: AutoExcludeConfig
): EligibilityDecision {
  // Stage A: Hard Vetoes
  if (desc.kind === 'contenteditable' && !config.enableContentEditable) {
    return { eligible: false, reason: 'config:contenteditable-disabled' };
  }

  if (desc.readOnly || desc.disabled) {
    return { eligible: false, reason: 'state:readonly-or-disabled' };
  }

  if (desc.optOutAttribute) {
    return { eligible: false, reason: 'attr:explicit-opt-out' };
  }

  if (desc.kind === 'input') {
    const normalizedType = (desc.inputType || 'text').toLowerCase();
    if (BLOCKED_INPUT_TYPES.has(normalizedType)) {
      return { eligible: false, reason: `input-type:${normalizedType}` };
    }
    if (normalizedType === 'search' && config.ignoreSearchInputs) {
      return { eligible: false, reason: 'input-type:search' };
    }
    if (normalizedType !== 'text' && normalizedType !== 'search') {
      return { eligible: false, reason: `input-type:${normalizedType}` };
    }
  }

  if (desc.role === 'searchbox' && config.ignoreSearchInputs) {
    return { eligible: false, reason: 'role:searchbox' };
  }

  if (desc.inputMode && BLOCKED_INPUTMODES.has(desc.inputMode.toLowerCase())) {
    return { eligible: false, reason: `inputmode:${desc.inputMode.toLowerCase()}` };
  }

  if (desc.hasPattern) {
    return { eligible: false, reason: 'attr:pattern-constrained' };
  }

  if (desc.maxLength > 0 && desc.maxLength <= 12) {
    return { eligible: false, reason: `attr:short-maxlength:${desc.maxLength}` };
  }

  if (desc.autocomplete) {
    const acTokens = desc.autocomplete.toLowerCase().split(/\s+/).filter(Boolean);
    for (const token of acTokens) {
      if (BLOCKED_AUTOCOMPLETE_TOKENS.has(token)) {
        return { eligible: false, reason: `autocomplete:${token}` };
      }
    }
  }

  if (desc.insideCodeEditor) {
    return { eligible: false, reason: 'ancestor:code-editor' };
  }

  if (desc.insideSpecializedWidget) {
    return { eligible: false, reason: 'ancestor:specialized-widget' };
  }

  if (
    desc.spellcheckAttr === 'false' &&
    config.respectSpellcheckFalse &&
    (desc.kind === 'input' || MONOSPACE_FONT_REGEX.test(desc.fontFamily))
  ) {
    return { eligible: false, reason: 'attr:spellcheck-false' };
  }

  if (!desc.visible || desc.width < 48 || desc.height < 18) {
    return { eligible: false, reason: 'geometry:hidden-or-tiny' };
  }

  // Stage B: Bilingual Semantic Metadata Scoring
  const rawMetadata = [
    desc.name,
    desc.id,
    desc.dataTestId,
    desc.ariaLabel,
    desc.placeholder,
    desc.labelText
  ].join(' ');

  const tokens = tokenizeMetadata(rawMetadata);
  const hasProseBodySignal = tokens.some((tok) => PROSE_BODY_TOKENS.has(tok));
  const isMonospace = MONOSPACE_FONT_REGEX.test(desc.fontFamily);

  let vetoScore = 0;
  let primaryReason = '';

  for (const token of tokens) {
    if (isCredentialToken(token)) {
      return { eligible: false, reason: `semantic:credential:${token}` };
    }

    if (desc.kind === 'input' && isContactOrIdentifierToken(token)) {
      if (token === 'mail' && hasProseBodySignal) {
        continue;
      }
      return { eligible: false, reason: `semantic:contact-or-id:${token}` };
    }

    if (TECHNICAL_AND_QUERY_TOKENS.has(token)) {
      if (token === 'search' || token === 'пошук' || token === 'пошуку') {
        if (!config.ignoreSearchInputs) continue;
      }
      const weight = desc.kind === 'input' ? 0.85 : isMonospace ? 0.85 : 0.35;
      if (weight > vetoScore) {
        vetoScore = weight;
        primaryReason = `semantic:technical:${token}`;
      }
    }
  }

  if (isMonospace && desc.spellcheckAttr === 'false') {
    vetoScore = Math.max(vetoScore, 0.9);
    primaryReason = primaryReason || 'style:monospace-no-spellcheck';
  }

  if (vetoScore >= VETO_SCORE_THRESHOLD) {
    return { eligible: false, reason: primaryReason || 'semantic:veto-threshold' };
  }

  return { eligible: true, kind: desc.kind };
}

/**
 * Fast text-level pre-filter before dispatching WASM RPC.
 * Carefully preserves normal Latin words so Ukrainian wrong-layout detection (e.g. "Ghbdtn") works.
 */
export function shouldAnalyzeText(text: string): boolean {
  const trimmed = text.trim();
  if (trimmed.length < 2) {
    return false;
  }

  if (PURE_NON_WORD_REGEX.test(trimmed)) {
    return false;
  }

  if (!/\s/.test(trimmed) && STANDALONE_TECHNICAL_TOKEN_REGEX.test(trimmed)) {
    return false;
  }

  return true;
}

function resolveEditableKind(element: HTMLElement): EditableKind | null {
  if (element.tagName === 'TEXTAREA') {
    return 'textarea';
  }
  if (element.tagName === 'INPUT') {
    return 'input';
  }
  if (element.isContentEditable) {
    const parentEditable = element.parentElement?.isContentEditable ?? false;
    if (!parentEditable) {
      return 'contenteditable';
    }
  }
  return null;
}

function resolveAssociatedLabelText(element: HTMLElement): string {
  const parts: string[] = [];

  if ('labels' in element && element.labels instanceof NodeList) {
    for (let i = 0; i < element.labels.length; i++) {
      const labelEl = element.labels.item(i);
      const text = labelEl?.textContent?.trim();
      if (text) parts.push(text.slice(0, 100));
    }
  }

  const labelledBy = element.getAttribute('aria-labelledby');
  if (labelledBy) {
    for (const refId of labelledBy.split(/\s+/)) {
      const refEl = document.getElementById(refId);
      const text = refEl?.textContent?.trim();
      if (text) parts.push(text.slice(0, 100));
    }
  }

  return parts.join(' ');
}

export function inspectElementDescriptor(element: HTMLElement): FieldDescriptor | null {
  const kind = resolveEditableKind(element);
  if (!kind) return null;

  const computed = window.getComputedStyle(element);
  const rect = element.getBoundingClientRect();

  const isInput = kind === 'input';
  const inputEl = isInput ? (element as HTMLInputElement) : null;
  const textareaEl = kind === 'textarea' ? (element as HTMLTextAreaElement) : null;

  const optOutAttribute =
    element.getAttribute('data-pero-ignore') === 'true' ||
    element.getAttribute('data-gramm') === 'false' ||
    element.getAttribute('data-enable-grammarly') === 'false' ||
    element.getAttribute('data-lt-active') === 'false';

  const readOnly =
    Boolean(inputEl?.readOnly || textareaEl?.readOnly) ||
    element.getAttribute('aria-readonly') === 'true';

  const disabled =
    Boolean(inputEl?.disabled || textareaEl?.disabled) ||
    element.getAttribute('aria-disabled') === 'true';

  const maxLengthRaw = inputEl?.maxLength ?? textareaEl?.maxLength ?? -1;

  return {
    kind,
    inputType: inputEl?.type ?? '',
    readOnly,
    disabled,
    optOutAttribute,
    spellcheckAttr: element.getAttribute('spellcheck'),
    autocomplete: element.getAttribute('autocomplete') ?? '',
    inputMode: element.getAttribute('inputmode') ?? '',
    hasPattern: element.hasAttribute('pattern'),
    maxLength: maxLengthRaw > 0 ? maxLengthRaw : -1,
    role: (element.getAttribute('role') ?? '').toLowerCase(),
    insideCodeEditor: Boolean(element.closest(CODE_EDITOR_ANCESTOR_SELECTOR)),
    insideSpecializedWidget: Boolean(element.closest(SPECIALIZED_WIDGET_SELECTOR)),
    width: rect.width,
    height: rect.height,
    visible:
      computed.display !== 'none' &&
      computed.visibility !== 'hidden' &&
      Number.parseFloat(computed.opacity || '1') > 0,
    fontFamily: computed.fontFamily ?? '',
    id: element.id ?? '',
    name: element.getAttribute('name') ?? '',
    placeholder: element.getAttribute('placeholder') ?? '',
    ariaLabel: element.getAttribute('aria-label') ?? '',
    dataTestId:
      element.getAttribute('data-testid') ??
      element.getAttribute('data-field') ??
      '',
    labelText: resolveAssociatedLabelText(element)
  };
}

export function classifyElementEligibility(
  element: HTMLElement,
  config: AutoExcludeConfig
): EligibilityDecision {
  const descriptor = inspectElementDescriptor(element);
  if (!descriptor) {
    return { eligible: false, reason: 'element:not-editable-host' };
  }
  return classifyFieldDescriptor(descriptor, config);
}
