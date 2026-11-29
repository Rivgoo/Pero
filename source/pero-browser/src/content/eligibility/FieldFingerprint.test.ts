import { describe, expect, it } from 'vitest';
import {
  computeFieldFingerprintFromMeta,
  isStableIdentifier
} from './FieldFingerprint';

describe('FieldFingerprint', () => {
  it('rejects unstable React/UUID/numeric IDs and prefers stable data-testid or name', () => {
    expect(isStableIdentifier(':r1a:')).toBe(false);
    expect(isStableIdentifier('input-1984723')).toBe(false);
    expect(isStableIdentifier('comment-body')).toBe(true);

    const dynamicFallback = computeFieldFingerprintFromMeta({
      tagName: 'TEXTAREA',
      dataTestId: '',
      id: ':r0:',
      name: 'issue_body',
      formActionPath: '/issues/new',
      ariaLabel: 'Опис задачі',
      role: '',
      placeholder: '',
      structuralPath: 'form[0]>textarea[0]'
    });

    expect(dynamicFallback.fingerprint).toBe('nm:textarea:/issues/new:issue_body');
    expect(dynamicFallback.label).toBe('textarea · Опис задачі');

    const testIdPriority = computeFieldFingerprintFromMeta({
      tagName: 'DIV',
      dataTestId: 'composer-editor',
      id: 'comment-1',
      name: '',
      formActionPath: '',
      ariaLabel: '',
      role: 'textbox',
      placeholder: '',
      structuralPath: ''
    });

    expect(testIdPriority.fingerprint).toBe('dt:div:composer-editor');
  });
});
