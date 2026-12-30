import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {SyncHealthUtils} from './sync-health.utils';

// FIS-153 (the FIS-116 concept): a stopped connection is said once, the same way on Home and Accounts.
const NOW = new Date('2026-09-15T12:30:00Z');

describe('SyncHealthUtils', () => {
  beforeEach(() => {
    vi.useFakeTimers({toFake: ['Date']});
    vi.setSystemTime(NOW);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('counts a refused credential, from the provider or its health, as waiting for the owner', () => {
    expect(SyncHealthUtils.needsReconnect('reauth_required')).toBe(true);
    expect(SyncHealthUtils.needsReconnect('reconnect_needed')).toBe(true);
    expect(SyncHealthUtils.needsReconnect('failed')).toBe(false);
    expect(SyncHealthUtils.stopped('failed')).toBe(true);
    expect(SyncHealthUtils.stopped('stale')).toBe(false);
  });

  it('dates the stop from the last good sync, and says so when there never was one', () => {
    expect(SyncHealthUtils.stoppedLine({lastSuccessfulSyncTimestamp: '2026-09-13T10:00:00Z'})).toBe(
      'Stopped 2d ago'
    );
    expect(SyncHealthUtils.stoppedLine({lastSuccessfulSyncTimestamp: null})).toBe('Never synced');
  });

  it('counts the connections in the banner title past two', () => {
    expect(
      SyncHealthUtils.bannerTitle([{name: 'Monzo'}, {name: 'Revolut'}, {name: 'Inzhur'}])
    ).toBe('3 connections stopped syncing');
    expect(SyncHealthUtils.bannerTitle([])).toBeNull();
  });
});
