import type { Diagnostic, TextEdit, TextSpan } from '../../contracts/engine.contracts';

export interface ApplyEditsResult {
  readonly ok: boolean;
  readonly text: string;
  readonly sortedEdits: ReadonlyArray<TextEdit>;
}

export interface AtomicReplacementResult {
  readonly ok: boolean;
  readonly span: TextSpan;
  readonly replacementText: string;
  readonly nextFullText: string;
  readonly caretAfterEdit: number;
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

/**
 * Collapses one or more non-overlapping edits into a single contiguous bounding replacement
 * so browsers preserve a single atomic Ctrl+Z Undo step.
 */
export function buildAtomicReplacement(
  text: string,
  edits: ReadonlyArray<TextEdit>
): AtomicReplacementResult {
  const applied = applyEditsToText(text, edits);
  if (!applied.ok || applied.sortedEdits.length === 0) {
    return {
      ok: false,
      span: { start: 0, length: 0 },
      replacementText: '',
      nextFullText: text,
      caretAfterEdit: 0
    };
  }

  const ascending = [...applied.sortedEdits].reverse();
  const first = ascending[0];
  const last = ascending[ascending.length - 1];
  if (!first || !last) {
    return {
      ok: false,
      span: { start: 0, length: 0 },
      replacementText: '',
      nextFullText: text,
      caretAfterEdit: 0
    };
  }

  const boundStart = first.span.start;
  const boundEnd = last.span.start + last.span.length;
  const tailLength = text.length - boundEnd;
  const replacementText = applied.text.slice(boundStart, applied.text.length - tailLength);

  return {
    ok: true,
    span: { start: boundStart, length: boundEnd - boundStart },
    replacementText,
    nextFullText: applied.text,
    caretAfterEdit: boundStart + replacementText.length
  };
}
