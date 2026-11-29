import { Diagnostic, TextEdit } from '../../shared/contracts';

export interface ApplyEditsResult {
  readonly ok: boolean;
  readonly text: string;
  readonly sortedEdits: ReadonlyArray<TextEdit>;
}

export function matchesDiagnosticOriginal(
  text: string,
  diagnostic: Pick<Diagnostic, 'span' | 'originalText'>
): boolean {
  const { start, length } = diagnostic.span;
  if (start < 0 || length < 0 || start + length > text.length) {
    return false;
  }

  return text.substring(start, start + length) === diagnostic.originalText;
}

export function sortEditsForApplication(
  edits: ReadonlyArray<TextEdit>
): ReadonlyArray<TextEdit> {
  return [...edits].sort((a, b) => {
    if (b.span.start !== a.span.start) {
      return b.span.start - a.span.start;
    }
    return b.span.length - a.span.length;
  });
}

export function applyEditsToText(
  text: string,
  edits: ReadonlyArray<TextEdit>
): ApplyEditsResult {
  if (edits.length === 0) {
    return { ok: false, text, sortedEdits: [] };
  }

  const sortedEdits = sortEditsForApplication(edits);
  let current = text;
  let prevEditStart = Number.MAX_SAFE_INTEGER;

  for (const edit of sortedEdits) {
    const start = edit.span.start;
    const end = start + edit.span.length;

    if (start < 0 || edit.span.length < 0 || end > current.length || end > prevEditStart) {
      return { ok: false, text, sortedEdits };
    }

    current = current.slice(0, start) + edit.replacementText + current.slice(end);
    prevEditStart = start;
  }

  return { ok: true, text: current, sortedEdits };
}
