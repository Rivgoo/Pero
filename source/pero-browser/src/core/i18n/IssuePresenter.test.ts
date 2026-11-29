import { describe, expect, it } from 'vitest';
import { Diagnostic } from '../../shared/contracts';
import { IssuePresenter } from './IssuePresenter';
import ukLocale from './locales/uk.json';

describe('IssuePresenter', () => {
  it('hydrates diagnostic titles, interpolated descriptions, and all FixKind labels', () => {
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
          kind: 'Delete',
          edits: [{ span: { start: 0, length: 5 }, replacementText: '' }],
          confidence: 0.5,
          displayLabelKey: 'fix.delete_whitespace'
        },
        {
          kind: 'Insert',
          edits: [{ span: { start: 5, length: 0 }, replacementText: ' ' }],
          confidence: 0.6
        },
        {
          kind: 'Delete',
          edits: [{ span: { start: 0, length: 1 }, replacementText: '' }],
          confidence: 0.7
        }
      ]
    };

    const hydrated = IssuePresenter.hydrate(diagnostic);

    expect(hydrated.title).toBe('Орфографічна помилка');
    expect(hydrated.description).toContain('«Првит»');
    expect(hydrated.hydratedFixes.map(f => f.label)).toEqual([
      'Привіт',
      'Видалити пробіл',
      'Вставити',
      'Видалити'
    ]);
  });

  it('interpolates char placeholder for structural delimiter diagnostics', () => {
    const diagnostic: Diagnostic = {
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

    const hydrated = IssuePresenter.hydrate(diagnostic);
    expect(hydrated.description).toContain('«(»');
    expect(hydrated.hydratedFixes[0]?.label).toBe('Видалити');
  });

  it('falls back cleanly on unknown rule IDs and exposes localized categories, severities, and dictionary CTA', () => {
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
    expect(unknown.description).toBe('Rule Id: FUTURE_RULE_X');
    expect(IssuePresenter.getCategoryLabel('Artifact')).toBe('Артефакти набору');
    expect(IssuePresenter.getSeverityLabel('Warning')).toBe('Попередження');
    expect(IssuePresenter.getAddToDictionaryLabel('Docker')).toBe('Додати «Docker» до словника');
    expect(Object.keys(ukLocale.rules).length).toBe(41);
  });
});
