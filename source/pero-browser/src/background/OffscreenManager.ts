import {
  OFFSCREEN_DOCUMENT_PATH,
  OFFSCREEN_IDLE_ALARM_NAME,
  OFFSCREEN_IDLE_DELAY_MINUTES
} from '../shared/config/constants';
import {
  MessageTypes,
  type MessageResponse,
  type PingOffscreenMessage
} from '../shared/contracts/messages.contracts';

export interface OffscreenPlatformAdapter {
  hasDocument(): Promise<boolean>;
  createDocument(url: string): Promise<void>;
  closeDocument(): Promise<void>;
  sendPing(): Promise<MessageResponse<void> | undefined>;
  scheduleIdleAlarm(name: string, delayInMinutes: number): Promise<void>;
  clearIdleAlarm(name: string): Promise<void>;
  delay(ms: number): Promise<void>;
}

const DEFAULT_PING_BACKOFF_MS: ReadonlyArray<number> = [
  25, 50, 75, 100, 150, 250, 400, 500, 750, 750
];

function createChromeOffscreenAdapter(): OffscreenPlatformAdapter {
  return {
    async hasDocument() {
      const contexts = await chrome.runtime.getContexts({
        contextTypes: [chrome.runtime.ContextType.OFFSCREEN_DOCUMENT]
      });
      return contexts.length > 0;
    },
    async createDocument(url) {
      await chrome.offscreen.createDocument({
        url,
        reasons: [chrome.offscreen.Reason.WORKERS],
        justification: 'Hosting .NET 11 WASM runtime for Ukrainian text analysis'
      });
    },
    async closeDocument() {
      await chrome.offscreen.closeDocument();
    },
    async sendPing() {
      const pingMsg: PingOffscreenMessage = {
        target: 'offscreen',
        type: MessageTypes.Ping
      };
      return (await chrome.runtime.sendMessage(pingMsg)) as MessageResponse<void> | undefined;
    },
    async scheduleIdleAlarm(name, delayInMinutes) {
      if (chrome.alarms) {
        await chrome.alarms.create(name, { delayInMinutes });
      }
    },
    async clearIdleAlarm(name) {
      if (chrome.alarms) {
        await chrome.alarms.clear(name);
      }
    },
    delay(ms) {
      return new Promise((resolve) => setTimeout(resolve, ms));
    }
  };
}

export class OffscreenHandshakeError extends Error {
  constructor(attempts: number) {
    super(`Offscreen WASM worker did not respond to handshake after ${attempts} attempts.`);
    this.name = 'OffscreenHandshakeError';
  }
}

export class OffscreenManager {
  private readonly adapter: OffscreenPlatformAdapter;
  private readonly pingBackoffMs: ReadonlyArray<number>;
  private readonly idleDelayMinutes: number;

  private creatingPromise: Promise<void> | null = null;
  private inFlightRequests = 0;

  constructor(
    adapter?: OffscreenPlatformAdapter,
    options?: {
      readonly pingBackoffMs?: ReadonlyArray<number>;
      readonly idleDelayMinutes?: number;
    }
  ) {
    this.adapter = adapter ?? createChromeOffscreenAdapter();
    this.pingBackoffMs = options?.pingBackoffMs ?? DEFAULT_PING_BACKOFF_MS;
    this.idleDelayMinutes = options?.idleDelayMinutes ?? OFFSCREEN_IDLE_DELAY_MINUTES;
  }

  getInFlightCount(): number {
    return this.inFlightRequests;
  }

  async hasOffscreenDocument(): Promise<boolean> {
    return this.adapter.hasDocument();
  }

  async beginRequest(): Promise<void> {
    this.inFlightRequests++;
    await this.adapter.clearIdleAlarm(OFFSCREEN_IDLE_ALARM_NAME);
  }

  async endRequest(): Promise<void> {
    this.inFlightRequests = Math.max(0, this.inFlightRequests - 1);
    if (this.inFlightRequests === 0) {
      await this.adapter.scheduleIdleAlarm(OFFSCREEN_IDLE_ALARM_NAME, this.idleDelayMinutes);
    }
  }

  async ensureCreated(): Promise<void> {
    const isCreated = await this.adapter.hasDocument();
    if (isCreated) {
      return;
    }

    if (!this.creatingPromise) {
      this.creatingPromise = this.createAndAwaitReady();
    }

    try {
      await this.creatingPromise;
    } finally {
      this.creatingPromise = null;
    }
  }

  async handleIdleAlarm(alarmName: string): Promise<boolean> {
    if (alarmName !== OFFSCREEN_IDLE_ALARM_NAME) {
      return false;
    }
    if (this.inFlightRequests > 0) {
      await this.adapter.scheduleIdleAlarm(OFFSCREEN_IDLE_ALARM_NAME, this.idleDelayMinutes);
      return false;
    }

    const exists = await this.adapter.hasDocument();
    if (exists) {
      await this.adapter.closeDocument();
      return true;
    }
    return false;
  }

  async restart(): Promise<void> {
    await this.adapter.clearIdleAlarm(OFFSCREEN_IDLE_ALARM_NAME);
    const exists = await this.adapter.hasDocument();
    if (exists) {
      await this.adapter.closeDocument();
    }
    await this.ensureCreated();
    await this.adapter.scheduleIdleAlarm(OFFSCREEN_IDLE_ALARM_NAME, this.idleDelayMinutes);
  }

  private async createAndAwaitReady(): Promise<void> {
    try {
      await this.adapter.createDocument(OFFSCREEN_DOCUMENT_PATH);
    } catch (error: unknown) {
      const message = error instanceof Error ? error.message : String(error);
      if (!message.includes('Only one offscreen')) {
        throw error;
      }
    }

    await this.waitForOffscreenListener();
  }

  private async waitForOffscreenListener(): Promise<void> {
    for (let attempt = 0; attempt < this.pingBackoffMs.length; attempt++) {
      try {
        const res = await this.adapter.sendPing();
        if (res?.success) {
          return;
        }
      } catch {
        // Offscreen module script is still evaluating its runtime.onMessage listener
      }

      const waitMs = this.pingBackoffMs[attempt] ?? 100;
      await this.adapter.delay(waitMs);
    }

    throw new OffscreenHandshakeError(this.pingBackoffMs.length);
  }
}
