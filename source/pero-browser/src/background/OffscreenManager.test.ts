import { describe, expect, it, vi } from 'vitest';
import { OFFSCREEN_IDLE_ALARM_NAME } from '../shared/config/constants';
import {
  OffscreenHandshakeError,
  OffscreenManager,
  type OffscreenPlatformAdapter
} from './OffscreenManager';

function createFakeAdapter(overrides: Partial<OffscreenPlatformAdapter> = {}) {
  let exists = false;
  let pingAttempt = 0;
  const alarms = new Map<string, number>();

  const adapter: OffscreenPlatformAdapter = {
    hasDocument: vi.fn(async () => exists),
    createDocument: vi.fn(async () => {
      exists = true;
    }),
    closeDocument: vi.fn(async () => {
      exists = false;
    }),
    sendPing: vi.fn(async () => {
      pingAttempt++;
      if (pingAttempt < 2) {
        throw new Error('Receiving end does not exist');
      }
      return { success: true };
    }),
    scheduleIdleAlarm: vi.fn(async (name, delay) => {
      alarms.set(name, delay);
    }),
    clearIdleAlarm: vi.fn(async (name) => {
      alarms.delete(name);
    }),
    delay: vi.fn(async () => undefined),
    ...overrides
  };

  return { adapter, alarms, getExists: () => exists };
}

describe('OffscreenManager', () => {
  it('creates offscreen document once and retries ping with backoff until ready', async () => {
    const { adapter, getExists } = createFakeAdapter();
    const manager = new OffscreenManager(adapter, { pingBackoffMs: [1, 2, 3] });

    await manager.ensureCreated();
    expect(getExists()).toBe(true);
    expect(adapter.createDocument).toHaveBeenCalledTimes(1);
    expect(adapter.sendPing).toHaveBeenCalledTimes(2);

    // Subsequent call short-circuits without recreating
    await manager.ensureCreated();
    expect(adapter.createDocument).toHaveBeenCalledTimes(1);
  });

  it('throws OffscreenHandshakeError when offscreen never responds (Regression B-08)', async () => {
    const { adapter } = createFakeAdapter({
      sendPing: vi.fn(async () => undefined)
    });
    const manager = new OffscreenManager(adapter, { pingBackoffMs: [1, 1, 1] });

    await expect(manager.ensureCreated()).rejects.toBeInstanceOf(OffscreenHandshakeError);
  });

  it('uses chrome.alarms and respects in-flight requests before closing offscreen (Regression B-07)', async () => {
    const { adapter, alarms, getExists } = createFakeAdapter();
    const manager = new OffscreenManager(adapter, { pingBackoffMs: [1, 1], idleDelayMinutes: 2 });

    await manager.beginRequest();
    await manager.ensureCreated();
    expect(alarms.has(OFFSCREEN_IDLE_ALARM_NAME)).toBe(false);

    // Idle alarm fires while request is still in flight -> must NOT close document
    const closedWhileBusy = await manager.handleIdleAlarm(OFFSCREEN_IDLE_ALARM_NAME);
    expect(closedWhileBusy).toBe(false);
    expect(getExists()).toBe(true);

    // Complete request -> schedules idle alarm
    await manager.endRequest();
    expect(alarms.get(OFFSCREEN_IDLE_ALARM_NAME)).toBe(2);

    // Idle alarm fires while idle -> closes offscreen document
    const closedWhenIdle = await manager.handleIdleAlarm(OFFSCREEN_IDLE_ALARM_NAME);
    expect(closedWhenIdle).toBe(true);
    expect(getExists()).toBe(false);
  });

  it('restarts offscreen document cleanly', async () => {
    const { adapter } = createFakeAdapter({
      sendPing: vi.fn(async () => ({ success: true }))
    });
    const manager = new OffscreenManager(adapter, { pingBackoffMs: [1] });

    await manager.ensureCreated();
    await manager.restart();

    expect(adapter.closeDocument).toHaveBeenCalledTimes(1);
    expect(adapter.createDocument).toHaveBeenCalledTimes(2);
  });
});
