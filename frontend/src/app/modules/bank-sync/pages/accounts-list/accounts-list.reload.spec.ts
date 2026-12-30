import {HttpErrorResponse} from '@angular/common/http';
import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';
import {CmnDialogService, CmnPullRefreshService} from '@lifekit-hq/ui';
import {type Observable, of, throwError} from 'rxjs';

import {type Institution} from '../../../../shared/models/wealth/wealth.model';
import {HoldingsStore} from '../../../holdings/store/holdings.store';
import {type SyncStreaksResult} from '../../models/sync-streak/sync-streak.model';
import {SyncStreakService} from '../../services/sync-streak.service';
import {AccountsStore} from '../../store/accounts/accounts.store';
import {ConnectStore} from '../../store/connect/connect.store';
import {SyncStreaksStore} from '../../store/sync-streaks/sync-streaks.store';
import {AccountsListComponent} from './accounts-list.component';

/** The streaks API's answers in call order. With them the page runs the real streaks store; without, a stand-in. */
type StreakReadings = Observable<SyncStreaksResult>[];

function setup(
  lastSyncedAt: ReturnType<typeof signal<number | null>>,
  load = vi.fn(),
  streaks?: {institutions: Institution[]; readings: StreakReadings}
) {
  let emissions = 0;
  const loadPositions = vi.fn((reloads: Observable<void>) => {
    reloads.subscribe(() => emissions++);
  });
  const store = {
    isLoading: signal(false),
    isEmpty: signal(false),
    errorMessage: signal(''),
    summary: signal(null),
    lastSyncedAt,
    load,
    institutionOpen: signal({}),
    closedAccounts: signal([]),
    accountNotes: signal({}),
    baseCurrency: signal('USD'),
    categorySections: signal(
      streaks
        ? [
            {
              category: 'banking',
              title: 'Banks',
              institutionNoun: 'bank',
              rowNoun: 'account',
              summary: {
                category: 'banking',
                totalInBaseCurrency: 1250.4,
                institutionCount: streaks.institutions.length,
                institutions: streaks.institutions,
              },
            },
          ]
        : []
    ),
    netWorthBreakdown: signal([]),
    netWorthHeadline: signal(null),
    isNetWorthUnavailable: signal(false),
    totalNetWorth: signal(0),
  };
  const getStreaks = vi.fn(() => streaks?.readings.shift() ?? of());
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      {provide: AccountsStore, useValue: store},
      {provide: ConnectStore, useValue: {}},
      {provide: CmnDialogService, useValue: {open: vi.fn()}},
      {provide: SyncStreakService, useValue: {getStreaks}},
    ],
  });
  TestBed.overrideComponent(AccountsListComponent, {
    set: {
      providers: [
        {provide: HoldingsStore, useValue: {positionsByProvider: signal({}), loadPositions}},
        streaks
          ? SyncStreaksStore
          : {provide: SyncStreaksStore, useValue: {streaks: signal([]), load: vi.fn()}},
      ],
    },
  });
  const fixture = TestBed.createComponent(AccountsListComponent);
  fixture.detectChanges();
  return {
    emissions: () => emissions,
    unattended: () => fixture.componentInstance.unattended().map(row => row.label),
    streakReads: () => getStreaks.mock.calls.length,
  };
}

describe('AccountsListComponent positions feed reload', () => {
  it('reloads the feed each time the summary reloads after its first load', () => {
    const lastSyncedAt = signal<number | null>(1);
    const feed = setup(lastSyncedAt);
    TestBed.tick();
    expect(feed.emissions()).toBe(0);

    lastSyncedAt.set(2);
    TestBed.tick();
    expect(feed.emissions()).toBe(1);

    lastSyncedAt.set(3);
    TestBed.tick();
    expect(feed.emissions()).toBe(2);
  });

  it('leaves the first summary load to the feed own initial load', () => {
    const lastSyncedAt = signal<number | null>(null);
    const feed = setup(lastSyncedAt);
    TestBed.tick();

    lastSyncedAt.set(1);
    TestBed.tick();

    expect(feed.emissions()).toBe(0);
  });
});

describe('AccountsListComponent pull to refresh', () => {
  it('registers the accounts reload for pull to refresh', async () => {
    const load = vi.fn();
    setup(signal<number | null>(null), load);
    const pullRefresh = TestBed.inject(CmnPullRefreshService);

    expect(pullRefresh.available()).toBe(true);
    await pullRefresh.refresh();

    expect(load).toHaveBeenCalledTimes(1);
  });

  // Reported defect: after a pull to refresh the unattended days lagged behind the accounts until the
  // page was opened again. The pull reads them again along with the accounts.
  describe('unattended days', () => {
    const syncedAt = '2026-12-30T07:55:00Z';
    const aib: Institution = {
      institutionId: 'inst-aib',
      provider: 'truelayer',
      name: 'AIB',
      category: 'banking',
      totalInBaseCurrency: 1250.4,
      syncStatus: 'synced',
      lastSyncTimestamp: syncedAt,
      lastSuccessfulSyncTimestamp: syncedAt,
      accounts: [
        {
          accountId: 'acc-aib-current',
          bankName: 'AIB',
          accountType: 'current',
          accountNumberLast4: '4417',
          currency: 'EUR',
          provider: 'truelayer',
          category: 'banking',
          currentBalance: 1250.4,
          balanceInBaseCurrency: 1250.4,
          syncStatus: 'synced',
          lastSyncTimestamp: syncedAt,
        },
      ],
    };
    const reading = (currentDays: number, asOf: string): Observable<SyncStreaksResult> =>
      of({
        asOf,
        targetDays: 14,
        allMeetTarget: true,
        accounts: [
          {
            provider: 'truelayer',
            kind: 'BankAccount',
            id: 'acc-aib-current',
            currentDays,
            longestDays: 40,
            lastResetReason: null,
            lastResetOn: null,
            trackedSince: '2026-11-01',
            awaitingReconsent: false,
            meetsTarget: true,
          },
        ],
      });
    const openedAt = Date.parse('2026-12-29T22:10:00Z');
    const pulledAt = Date.parse('2026-12-30T09:30:00Z');

    function pullTo(lastSyncedAt: ReturnType<typeof signal<number | null>>) {
      // The real store stamps the summary's arrival in lastSyncedAt.
      return vi.fn(() => lastSyncedAt.set(pulledAt));
    }

    it('reads the unattended days again with the accounts', async () => {
      const lastSyncedAt = signal<number | null>(openedAt);
      const page = setup(lastSyncedAt, pullTo(lastSyncedAt), {
        institutions: [aib],
        readings: [reading(22, '2026-12-29'), reading(23, '2026-12-30')],
      });
      TestBed.tick();
      expect(page.unattended()).toEqual(['22 days in a row']);

      await TestBed.inject(CmnPullRefreshService).refresh();
      TestBed.tick();

      expect(page.streakReads()).toBe(2);
      expect(page.unattended()).toEqual(['23 days in a row']);
    });

    it('leaves the days out when they fail to load again, rather than keep the old count', async () => {
      const lastSyncedAt = signal<number | null>(openedAt);
      const page = setup(lastSyncedAt, pullTo(lastSyncedAt), {
        institutions: [aib],
        readings: [
          reading(22, '2026-12-29'),
          throwError(() => new HttpErrorResponse({status: 503, url: '/api/v1/sync-streaks'})),
        ],
      });
      TestBed.tick();
      expect(page.unattended()).toEqual(['22 days in a row']);

      await TestBed.inject(CmnPullRefreshService).refresh();
      TestBed.tick();

      expect(page.unattended()).toEqual([]);
    });
  });
});
