import { describe, expect, it } from 'vitest';
import type { Diagnostic } from '../../shared/contracts/engine.contracts';
import { IssuePresenter } from './IssuePresenter';
import ukLocale from './locales/uk.json';

describe('IssuePresenter', () => {
  it('hydrates diagnostic titles, channels, underline variants, and structured fixes', () => {
    const diagnostic: Diagnostic = {
      ruleId: 'UK_UA_SPELLING_ERROR',
      category: 'Spelling',
      severity: 'Error',
      span: { start: 0, length: 5 },
      originalText: 'Првит',
      messageArgs: { word: 'Првит' },
      confidence: 0.92,
      fixes: [
        {
          kind: 'Replace',
          edits: [{ span: { start: 0, length: 5 }, replacementText: 'Привіт' }],
          confidence: 0.92
        },
        {
          kind: 'Replace',
          edits: [{ span: { start: 0, length: 5 }, replacementText: 'Привів' }],
          confidence: 0.65
        }
      ]
    };

    const hydrated = IssuePresenter.hydrate(diagnostic);

    expect(hydrated.title).toBe('Орфографічна помилка');
    expect(hydrated.description).toContain('«Првит»');
    expect(hydrated.channel).toBe('spelling');
    expect(hydrated.underlineVariant).toBe('wavy');
    expect(hydrated.hydratedFixes[0]?.tone).toBe('primary');
    expect(hydrated.hydratedFixes[1]?.tone).toBe('secondary');
    expect(hydrated.hydratedFixes.map((f) => f.label)).toEqual(['Привіт', 'Привів']);
  });

  it('hydrates UMIAS grammar agreement diagnostics with governor, word, and suggestion arguments', () => {
    const diagnostic: Diagnostic = {
      ruleId: 'UK_UA_GRAMMAR_PREPOSITION_CASE',
      category: 'Grammar',
      severity: 'Warning',
      span: { start: 16, length: 5 },
      originalText: 'книга',
      messageArgs: { governor: 'без', word: 'книга', suggestion: 'книги' },
      confidence: 0.92,
      fixes: [
        {
          kind: 'Replace',
          edits: [{ span: { start: 16, length: 5 }, replacementText: 'книги' }],
          confidence: 0.92
        }
      ]
    };

    const hydrated = IssuePresenter.hydrate(diagnostic);

    expect(hydrated.title).toBe('Відмінок після прийменника');
    expect(hydrated.description).toContain('«без»');
    expect(hydrated.description).toContain('«книга»');
    expect(hydrated.description).toContain('«книги»');
    expect(hydrated.channel).toBe('grammar');
  });

  it('never renders invisible blank pills for whitespace-only replacements (Regression B-02)', () => {
    const multiSpace: Diagnostic = {
      ruleId: 'UK_UA_SPACING_MULTIPLE_SPACES',
      category: 'Spacing',
      severity: 'Warning',
      span: { start: 6, length: 3 },
      originalText: '   ',
      confidence: 1,
      fixes: [
        {
          kind: 'Replace',
          edits: [{ span: { start: 6, length: 3 }, replacementText: ' ' }],
          confidence: 1
        }
      ]
    };

    const hydrated = IssuePresenter.hydrate(multiSpace);
    expect(hydrated.hydratedFixes[0]?.label).toBe('Один пробіл');
    expect(hydrated.hydratedFixes[0]?.iconHint).toBe('space');
    expect(hydrated.channel).toBe('mechanics');

    const insertSpace: Diagnostic = {
      ruleId: 'UK_UA_PUNCT_MISSING_SPACE_AFTER',
      category: 'Punctuation',
      severity: 'Warning',
      span: { start: 6, length: 0 },
      originalText: '',
      confidence: 1,
      fixes: [
        {
          kind: 'Insert',
          edits: [{ span: { start: 6, length: 0 }, replacementText: ' ' }],
          confidence: 1
        }
      ]
    };

    const hydratedInsert = IssuePresenter.hydrate(insertSpace);
    expect(hydratedInsert.hydratedFixes[0]?.label).toBe('Додати пробіл');
    expect(hydratedInsert.hydratedFixes[0]?.iconHint).toBe('space');
  });

  it('escapes $ replacement patterns safely during interpolation (Regression B-03)', () => {
    const malicious: Diagnostic = {
      ruleId: 'UK_UA_SPELLING_ERROR',
      category: 'Spelling',
      severity: 'Error',
      span: { start: 0, length: 8 },
      originalText: '$&слово$',
      messageArgs: { word: '$&слово$' },
      confidence: 0.9,
      fixes: []
    };

    const hydrated = IssuePresenter.hydrate(malicious);
    expect(hydrated.description).toContain('«$&слово$»');
    expect(hydrated.description).not.toContain('{word}');
  });

  it('formats single-character delete pills and typographic dash diff previews cleanly', () => {
    const bracket: Diagnostic = {
      ruleId: 'UK_UA_STRUCTURAL_UNMATCHED_OPEN',
      category: 'Typography',
      severity: 'Warning',
      span: { start: 7, length: 1 },
      originalText: '(',
      messageArgs: { char: '(' },
      confidence: 0.85,
      fixes: [
        {
          kind: 'Delete',
          edits: [{ span: { start: 7, length: 1 }, replacementText: '' }],
          confidence: 0.85,
          displayLabelKey: 'fix.delete_symbol'
        }
      ]
    };

    const hydratedBracket = IssuePresenter.hydrate(bracket);
    expect(hydratedBracket.hydratedFixes[0]?.label).toBe('Видалити «(»');
    expect(hydratedBracket.hydratedFixes[0]?.tone).toBe('destructive');
    expect(hydratedBracket.hydratedFixes[0]?.iconHint).toBe('delete');

    const dashRange: Diagnostic = {
      ruleId: 'UK_UA_NUM_WRONG_DASH_RANGE',
      category: 'Typography',
      severity: 'Warning',
      span: { start: 0, length: 5 },
      originalText: '10-20',
      confidence: 0.95,
      fixes: [
        {
          kind: 'Replace',
          edits: [{ span: { start: 0, length: 5 }, replacementText: '10–20' }],
          confidence: 0.95
        }
      ]
    };

    const hydratedRange = IssuePresenter.hydrate(dashRange);
    expect(hydratedRange.hydratedFixes[0]?.previewBefore).toBe('10-20');
    expect(hydratedRange.hydratedFixes[0]?.secondaryHint).toBe('коротке тире');
  });

  it('covers all 55 Ukrainian rules and falls back cleanly on unknown rule IDs', () => {
    expect(Object.keys(ukLocale.rules).length).toBe(55);

    const unknown = IssuePresenter.hydrate({
      ruleId: 'FUTURE_RULE_X',
      category: 'Style',
      severity: 'Info',
      span: { start: 0, length: 3 },
      originalText: 'abc',
      confidence: 1,
      fixes: []
    });

    expect(unknown.title).toBe('FUTURE_RULE_X');
    expect(unknown.description).toBe('Правило: FUTURE_RULE_X');
    expect(unknown.channel).toBe('style');
    expect(unknown.underlineVariant).toBe('dashed');
    expect(IssuePresenter.getAddToDictionaryLabel('Docker')).toBe('Додати «Docker» до словника');
    expect(IssuePresenter.getIgnoreSessionLabel('Docker')).toBe('Пропустити «Docker» у цій сесії');
  });
});
