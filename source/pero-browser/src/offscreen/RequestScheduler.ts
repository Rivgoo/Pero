/**
 * Tracks monotonic request sequences per writing session so superseded analysis requests
 * queued while WASM is booting or busy are dropped without wasting CPU cycles.
 */
export class RequestScheduler {
  private readonly latestSequences = new Map<string, number>();
  private readonly maxTrackedSessions: number;

  constructor(maxTrackedSessions: number = 128) {
    this.maxTrackedSessions = maxTrackedSessions;
  }

  register(sessionKey: string | undefined, sequence: number | undefined): void {
    if (!sessionKey || sequence === undefined) return;

    const current = this.latestSequences.get(sessionKey);
    if (current === undefined || sequence > current) {
      if (this.latestSequences.size >= this.maxTrackedSessions && !this.latestSequences.has(sessionKey)) {
        const oldestKey = this.latestSequences.keys().next().value;
        if (oldestKey !== undefined) {
          this.latestSequences.delete(oldestKey);
        }
      }
      this.latestSequences.set(sessionKey, sequence);
    }
  }

  isSuperseded(sessionKey: string | undefined, sequence: number | undefined): boolean {
    if (!sessionKey || sequence === undefined) return false;
    const latest = this.latestSequences.get(sessionKey);
    return latest !== undefined && sequence < latest;
  }

  clearSession(sessionKey: string): void {
    this.latestSequences.delete(sessionKey);
  }
}
