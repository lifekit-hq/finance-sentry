import {TestBed} from '@angular/core/testing';
import {provideRouter, Router} from '@angular/router';
import {of} from 'rxjs';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {
  type Institution,
  type SyncStatus,
  type WealthSummaryResponse,
} from '../../../../shared/models/wealth/wealth.model';
import {WealthService} from '../../services/wealth.service';
import {SyncBannerStore} from '../../store/sync-banner/sync-banner.store';
import {SyncBannerComponent} from './sync-banner.component';

// FIS-153 (the FIS-116 concept): Home's banner says once that a connection stopped, when, and offers
// the one step that brings it back.
const NOW = new Date('2026-09-15T12:30:00Z');

function institution(name: string, provider: string, syncStatus: SyncStatus): Institution {
  return {
    institutionId: `${provider}-1`,
    provider,
    name,
    category: 'banking',
    totalInBaseCurrency: 4200,
    syncStatus,
    lastSyncTimestamp: '2026-09-15T10:00:00Z',
    lastSuccessfulSyncTimestamp: '2026-09-13T10:00:00Z',
    accounts: [],
    cards: null,
  };
}

function render(institutions: Institution[]) {
  const summary: WealthSummaryResponse = {
    totalNetWorth: 4200,
    baseCurrency: 'EUR',
    appliedFilters: {category: null, provider: null},
    categories: [
      {
        category: 'banking',
        totalInBaseCurrency: 4200,
        institutionCount: institutions.length,
        institutions,
      },
    ],
  };
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      SyncBannerStore,
      {provide: WealthService, useValue: {getSummary: () => of(summary)}},
    ],
  });
  const fixture = TestBed.createComponent(SyncBannerComponent);
  fixture.detectChanges();
  const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  return {el: fixture.nativeElement as HTMLElement, navigate};
}

const text = (el: Element | null): string => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

describe('SyncBannerComponent', () => {
  beforeEach(() => {
    vi.useFakeTimers({toFake: ['Date']});
    vi.setSystemTime(NOW);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('names the connection that stopped, when, and why', () => {
    const {el} = render([
      institution('Monzo', 'truelayer', 'reauth_required'),
      institution('Binance', 'binance', 'synced'),
    ]);

    expect(text(el.querySelector('[data-testid="sync-banner"]'))).toContain(
      'Monzo stopped syncing'
    );
    expect(text(el.querySelector('[data-testid="sync-banner"]'))).toContain(
      'Stopped 2d ago. Its balances stay as they were until you sign in again.'
    );
  });

  it("opens that connection's reconnect flow on Accounts", () => {
    const {el, navigate} = render([institution('Monzo', 'truelayer', 'reconnect_needed')]);

    el.querySelector<HTMLButtonElement>('[data-testid="sync-banner-action"] button')?.click();

    expect(navigate).toHaveBeenCalledWith(['/accounts/list'], {
      queryParams: {reconnect: 'truelayer'},
    });
  });

  it('names two stopped connections and opens Accounts for both', () => {
    const {el, navigate} = render([
      institution('Monzo', 'truelayer', 'reauth_required'),
      institution('Revolut', 'enablebanking', 'reauth_required'),
    ]);

    expect(text(el.querySelector('[data-testid="sync-banner"]'))).toContain(
      'Monzo and Revolut stopped syncing'
    );
    expect(text(el.querySelector('[data-testid="sync-banner-action"]'))).toBe('Open accounts');
    el.querySelector<HTMLButtonElement>('[data-testid="sync-banner-action"] button')?.click();
    expect(navigate).toHaveBeenCalledWith(['/accounts/list'], {queryParams: {}});
  });

  it('shows nothing while every connection syncs, or one only failed and retries', () => {
    const {el} = render([
      institution('Monzo', 'truelayer', 'synced'),
      institution('Binance', 'binance', 'failed'),
    ]);

    expect(el.querySelector('[data-testid="sync-banner"]')).toBeNull();
  });
});
