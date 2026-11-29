import { StorageKeys } from '../../shared/config/constants';
import { sanitizePreferences, storageRepository } from './StorageRepository';

export class DebugLogger {
  private static instance: DebugLogger | null = null;
  private isEnabled = false;

  private constructor() {
    this.initializeState();
    this.watchStorage();
  }

  static getInstance(): DebugLogger {
    if (!DebugLogger.instance) {
      DebugLogger.instance = new DebugLogger();
    }
    return DebugLogger.instance;
  }

  getIsEnabled(): boolean {
    return this.isEnabled;
  }

  setEnabled(enabled: boolean): void {
    this.isEnabled = enabled;
  }

  logRequest(operation: string, json: string): void {
    if (!this.isEnabled) return;
    this.printGroup(`⬆️ Pero [${operation}]: To .NET`, json);
  }

  logResponse(operation: string, json: string, durationMs: number): void {
    if (!this.isEnabled) return;
    this.printGroup(`⬇️ Pero [${operation}]: From .NET (${durationMs.toFixed(2)} ms)`, json);
  }

  private initializeState(): void {
    storageRepository
      .getPreferences()
      .then((prefs) => {
        this.isEnabled = prefs.debugMode;
      })
      .catch((error: unknown) => {
        console.warn('Pero: Failed to read debug logging preference:', error);
      });
  }

  private watchStorage(): void {
    storageRepository.subscribe((changes) => {
      const prefChange = changes[StorageKeys.Preferences];
      if (prefChange?.newValue !== undefined) {
        this.isEnabled = sanitizePreferences(prefChange.newValue).debugMode;
      }
    });
  }

  private printGroup(title: string, json: string): void {
    try {
      const parsed: unknown = JSON.parse(json);
      console.groupCollapsed(title);
      console.log(parsed);
      console.log('Raw:', json);
      console.groupEnd();
    } catch {
      console.groupCollapsed(title);
      console.log('Raw (Parse Failed):', json);
      console.groupEnd();
    }
  }
}
