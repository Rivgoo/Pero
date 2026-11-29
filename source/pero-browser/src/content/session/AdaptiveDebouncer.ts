const SENTENCE_BOUNDARY_CHARS = new Set(['.', '!', '?', '\n']);

export function computeAdaptiveDelayMs(textLength: number, isBoundaryTrigger: boolean): number {
  if (isBoundaryTrigger) {
    return 140;
  }
  if (textLength < 1_500) {
    return 320;
  }
  if (textLength < 8_000) {
    return 500;
  }
  return 700;
}

export function isSentenceBoundaryInput(data: string | null | undefined, inputType?: string): boolean {
  if (inputType === 'insertFromPaste' || inputType === 'insertLineBreak') {
    return true;
  }
  if (!data || data.length === 0) {
    return false;
  }
  const lastChar = data[data.length - 1];
  return lastChar !== undefined && SENTENCE_BOUNDARY_CHARS.has(lastChar);
}

export class AdaptiveDebouncer {
  private timer: number | null = null;

  schedule(delayMs: number, callback: () => void): void {
    this.cancel();
    this.timer = window.setTimeout(() => {
      this.timer = null;
      callback();
    }, delayMs);
  }

  cancel(): void {
    if (this.timer !== null) {
      window.clearTimeout(this.timer);
      this.timer = null;
    }
  }
}
