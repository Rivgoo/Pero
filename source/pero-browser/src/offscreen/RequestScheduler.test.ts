import { describe, expect, it } from 'vitest';
import { RequestScheduler } from './RequestScheduler';

describe('RequestScheduler', () => {
  it('marks older queued sequences for the same session as superseded while keeping latest active', () => {
    const scheduler = new RequestScheduler();

    scheduler.register('tab-1:field-a', 1);
    expect(scheduler.isSuperseded('tab-1:field-a', 1)).toBe(false);

    scheduler.register('tab-1:field-a', 3);
    expect(scheduler.isSuperseded('tab-1:field-a', 1)).toBe(true);
    expect(scheduler.isSuperseded('tab-1:field-a', 2)).toBe(true);
    expect(scheduler.isSuperseded('tab-1:field-a', 3)).toBe(false);

    // Independent session is unaffected
    scheduler.register('tab-2:field-b', 1);
    expect(scheduler.isSuperseded('tab-2:field-b', 1)).toBe(false);
  });

  it('ignores requests without sessionKey/sequence and bounds tracked session map', () => {
    const scheduler = new RequestScheduler(2);
    expect(scheduler.isSuperseded(undefined, undefined)).toBe(false);

    scheduler.register('s1', 5);
    scheduler.register('s2', 5);
    scheduler.register('s3', 5);

    expect(scheduler.isSuperseded('s1', 1)).toBe(false);
    expect(scheduler.isSuperseded('s3', 1)).toBe(true);
  });
});
