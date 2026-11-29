import type { EditableKind } from '../eligibility/FieldEligibilityClassifier';
import { ContentEditableAdapter } from './ContentEditableAdapter';
import { FormControlAdapter } from './FormControlAdapter';
import type { IEditableTargetAdapter } from './IEditableTargetAdapter';

export function createTargetAdapter(
  element: HTMLElement,
  kind: EditableKind,
  mirrorRoot: HTMLElement
): IEditableTargetAdapter {
  if (kind === 'contenteditable') {
    return new ContentEditableAdapter(element);
  }
  return new FormControlAdapter(element as HTMLInputElement | HTMLTextAreaElement, mirrorRoot);
}
