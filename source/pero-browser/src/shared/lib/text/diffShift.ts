import type { PresentedDiagnostic, PresentedFix, TextEdit, TextSpan } from '../../contracts/engine.contracts';

export interface TextEditWindow {
  readonly start: number;
  readonly oldEnd: number;
  readonly newEnd: number;
  readonly delta: number;
}

/**
 * Computes the minimal contiguous changed window between previous and next UTF-16 strings in O(N) time.
 */
export function computeTextEditWindow(previousText: string, nextText: string): TextEditWindow | null {
  if (previousText === nextText) {
    return null;
  }

  const prevLen = previousText.length;
  const nextLen = nextText.length;
  const minLen = Math.min(prevLen, nextLen);

  let prefix = 0;
  while (prefix < minLen && previousText.charCodeAt(prefix) === nextText.charCodeAt(prefix)) {
    prefix++;
  }

  let suffix = 0;
  const maxSuffix = minLen - prefix;
  while (
    suffix < maxSuffix &&
    previousText.charCodeAt(prevLen - 1 - suffix) === nextText.charCodeAt(nextLen - 1 - suffix)
  ) {
    suffix++;
  }

  return {
    start: prefix,
    oldEnd: prevLen - suffix,
    newEnd: nextLen - suffix,
    delta: nextLen - prevLen
  };
}

function shiftSpan(span: TextSpan, delta: number): TextSpan {
  return {
    start: Math.max(0, span.start + delta),
    length: span.length
  };
}

function shiftEdit(edit: TextEdit, delta: number): TextEdit {
  return {
    span: shiftSpan(edit.span, delta),
    replacementText: edit.replacementText
  };
}

function shiftFix(fix: PresentedFix, delta: number): PresentedFix {
  return {
    ...fix,
    edits: fix.edits.map((edit) => shiftEdit(edit, delta))
  };
}

/**
 * Optimistically preserves diagnostics outside the edited window while shifting downstream spans
 * by `delta` and invalidating diagnostics that intersect or touch the user's active edit.
 */
export function shiftDiagnosticsAfterEdit(
  previousText: string,
  nextText: string,
  diagnostics: ReadonlyArray<PresentedDiagnostic>
): ReadonlyArray<PresentedDiagnostic> {
  if (diagnostics.length === 0) {
    return diagnostics;
  }

  const diff = computeTextEditWindow(previousText, nextText);
  if (!diff) {
    return diagnostics;
  }

  const surviving: PresentedDiagnostic[] = [];
  const touchStart = Math.max(0, diff.start - 1);
  const touchOldEnd = diff.oldEnd + 1;

  for (const diag of diagnostics) {
    const diagStart = diag.span.start;
    const diagEnd = diagStart + diag.span.length;

    if (diagEnd < touchStart) {
      surviving.push(diag);
      continue;
    }

    if (diagStart > touchOldEnd) {
      const shiftedSpan = shiftSpan(diag.span, diff.delta);
      const shiftedEnd = shiftedSpan.start + shiftedSpan.length;
      if (shiftedEnd <= nextText.length && nextText.slice(shiftedSpan.start, shiftedEnd) === diag.originalText) {
        surviving.push({
          ...diag,
          span: shiftedSpan,
          fixes: diag.fixes.map((fix) => ({
            ...fix,
            edits: fix.edits.map((edit) => shiftEdit(edit, diff.delta))
          })),
          hydratedFixes: diag.hydratedFixes.map((fix) => shiftFix(fix, diff.delta))
        });
      }
    }
  }

  return surviving;
}
