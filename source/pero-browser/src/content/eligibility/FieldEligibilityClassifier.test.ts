import { describe, expect, it } from 'vitest';
import { DEFAULT_AUTO_EXCLUDE } from '../../shared/contracts/storage.contracts';
import {
  classifyFieldDescriptor,
  shouldAnalyzeText,
  type FieldDescriptor
} from './FieldEligibilityClassifier';

function makeDescriptor(overrides: Partial<FieldDescriptor> = {}): FieldDescriptor {
  return {
    kind: 'input',
    inputType: 'text',
    readOnly: false,
    disabled: false,
    optOutAttribute: false,
    spellcheckAttr: null,
    autocomplete: '',
    inputMode: '',
    hasPattern: false,
    maxLength: -1,
    role: '',
    insideCodeEditor: false,
    insideSpecializedWidget: false,
    width: 320,
    height: 40,
    visible: true,
    fontFamily: 'system-ui, sans-serif',
    id: '',
    name: '',
    placeholder: '',
    ariaLabel: '',
    dataTestId: '',
    labelText: '',
    ...overrides
  };
}

describe('FieldEligibilityClassifier', () => {
  it('hard-blocks password, email, url, tel, number, date, and search (when configured) inputs', () => {
    const blocked = ['password', 'email', 'url', 'tel', 'number', 'date', 'search'];
    for (const inputType of blocked) {
      const res = classifyFieldDescriptor(makeDescriptor({ inputType }), DEFAULT_AUTO_EXCLUDE);
      expect(res.eligible).toBe(false);
    }

    const searchAllowed = classifyFieldDescriptor(
      makeDescriptor({ inputType: 'search' }),
      { ...DEFAULT_AUTO_EXCLUDE, ignoreSearchInputs: false }
    );
    expect(searchAllowed.eligible).toBe(true);
  });

  it('hard-blocks WHATWG autocomplete tokens, inputmode, pattern, short maxlength, and opt-outs', () => {
    expect(
      classifyFieldDescriptor(makeDescriptor({ autocomplete: 'section-billing cc-number' }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(makeDescriptor({ autocomplete: 'one-time-code' }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(makeDescriptor({ inputMode: 'numeric' }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(makeDescriptor({ hasPattern: true }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(makeDescriptor({ maxLength: 6 }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(makeDescriptor({ optOutAttribute: true }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
  });

  it('detects English and Ukrainian semantic sensitive fields without false positives on prose', () => {
    expect(
      classifyFieldDescriptor(makeDescriptor({ name: 'userEmail' }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(makeDescriptor({ placeholder: 'Введіть пароль…' }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(makeDescriptor({ labelText: 'Номер телефону' }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(makeDescriptor({ id: 'promo_code_input' }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);

    // Must NOT falsely exclude normal prose inputs ("title" != "tel", "mailBody" textarea is prose)
    expect(
      classifyFieldDescriptor(makeDescriptor({ name: 'articleTitle', placeholder: 'Заголовок статті' }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(true);
    expect(
      classifyFieldDescriptor(
        makeDescriptor({ kind: 'textarea', name: 'mailBody', height: 180 }),
        DEFAULT_AUTO_EXCLUDE
      ).eligible
    ).toBe(true);
  });

  it('excludes code editors, specialized widgets, tiny honeypots, and monospace code areas', () => {
    expect(
      classifyFieldDescriptor(makeDescriptor({ kind: 'textarea', insideCodeEditor: true }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(makeDescriptor({ insideSpecializedWidget: true }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(makeDescriptor({ width: 24, height: 24 }), DEFAULT_AUTO_EXCLUDE).eligible
    ).toBe(false);
    expect(
      classifyFieldDescriptor(
        makeDescriptor({ kind: 'textarea', fontFamily: 'JetBrains Mono, monospace', spellcheckAttr: 'false' }),
        DEFAULT_AUTO_EXCLUDE
      ).eligible
    ).toBe(false);
  });

  it('shouldAnalyzeText skips pure numbers/URLs/UUIDs while preserving wrong-layout Latin text', () => {
    expect(shouldAnalyzeText('')).toBe(false);
    expect(shouldAnalyzeText('123456')).toBe(false);
    expect(shouldAnalyzeText('https://github.com/pero/pero')).toBe(false);
    expect(shouldAnalyzeText('user@example.com')).toBe(false);
    expect(shouldAnalyzeText('550e8400-e29b-41d4-a716-446655440000')).toBe(false);

    // Must pass to allow UK_UA_ARTIFACT_WRONG_LAYOUT ("Ghbdtn" -> "Привіт")
    expect(shouldAnalyzeText('Ghbdtn')).toBe(true);
    expect(shouldAnalyzeText('Привіт, світ!')).toBe(true);
  });
});
