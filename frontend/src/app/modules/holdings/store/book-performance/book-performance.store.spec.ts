import {HttpErrorResponse} from '@angular/common/http';
import {TestBed} from '@angular/core/testing';
import {of, throwError} from 'rxjs';
import {beforeEach, describe, expect, it, vi} from 'vitest';

import {
  type BookPerformance,
  type BookPerformancePeriod,
} from '../../models/book-performance/book-performance.model';
import {
  type TrackRecord,
  type TrackRecordRow,
} from '../../models/book-performance/track-record.model';
import {BookPerformanceService} from '../../services/book-performance.service';
import {TrackRecordService} from '../../services/track-record.service';
import {BookPerformanceStore} from './book-performance.store';

const HTTP_SERVER_ERROR = 500;

const period = (overrides: Partial<BookPerformancePeriod> = {}): BookPerformancePeriod => ({
  bookTwr: 0.12,
  spyTwr: 0.1,
  delta: 0.02,
  bookTwrFrom: '2025-10-19',
  bookTwrTo: '2026-10-19',
  bookTwrReasons: [],
  bookTwrQuality: 'COMPLETE',
  ...overrides,
});

const performance = (periods: BookPerformancePeriod[]): BookPerformance => ({
  periods,
  asOf: '2026-10-19',
});

const EMPTY_TRACK_RECORD: TrackRecord = {rule: {window: 'ThreeMonths'}, rows: []};

const row = (overrides: Partial<TrackRecordRow> = {}): TrackRecordRow => ({
  scope: 'Sleeve',
  label: 'Equities',
  window: 'ThreeMonths',
  sustainedUnderperformance: true,
  ...overrides,
});

describe('BookPerformanceStore', () => {
  const getPerformance = vi.fn();
  const getTrackRecord = vi.fn();

  const create = (
    response: BookPerformance | HttpErrorResponse,
    trackRecord: TrackRecord | HttpErrorResponse = EMPTY_TRACK_RECORD
  ) => {
    getPerformance.mockReset();
    getTrackRecord.mockReset();
    getTrackRecord.mockReturnValue(
      trackRecord instanceof HttpErrorResponse ? throwError(() => trackRecord) : of(trackRecord)
    );
    getPerformance.mockReturnValue(
      response instanceof HttpErrorResponse ? throwError(() => response) : of(response)
    );
    TestBed.configureTestingModule({
      providers: [
        BookPerformanceStore,
        {provide: BookPerformanceService, useValue: {getPerformance}},
        {provide: TrackRecordService, useValue: {getTrackRecord}},
      ],
    });
    return TestBed.inject(BookPerformanceStore);
  };

  beforeEach(() => {
    TestBed.resetTestingModule();
  });

  it('reads the rolling 12 months from the 1Y period', () => {
    const store = create(
      performance([
        period({period: 2, bookTwr: 0.01, bookTwrFrom: '2026-07-19'}),
        period({period: 3}),
      ])
    );

    expect(getPerformance).toHaveBeenCalledOnce();
    expect(store.status()).toBe('success');
    const oneYear = store.oneYear();
    expect(oneYear?.from).toBe('2025-10-19');
    expect(oneYear?.bookReturn).toBe('+12.0%');
    expect(oneYear?.benchmarkReturn).toBe('+10.0%');
    expect(oneYear?.qqqReturn).toBeNull();
  });

  it('reads QQQ over the same window when it was measured', () => {
    const store = create(performance([period({period: 3, qqqTwr: 0.145, qqqDelta: -0.025})]));

    expect(store.oneYear()?.qqqReturn).toBe('+14.5%');
  });

  it('leaves the 12 months unmeasured when SPY was not measured over the book dates', () => {
    const store = create(performance([period({period: 3, spyTwr: null, delta: null})]));

    expect(store.oneYear()).toBeNull();
  });

  it('carries the book return quality and reasons as a TWR headline', () => {
    const reasons = [{code: 'UNKNOWN_FLOW', source: 'ibkr'}];
    const store = create(
      performance([period({period: 3, bookTwrQuality: 'ESTIMATED', bookTwrReasons: reasons})])
    );

    expect(store.oneYear()?.headline).toEqual({
      amount: null,
      percent: 12,
      method: 'TWR',
      scope: 'sleeve:brokerage',
      window: {from: '2025-10-19', to: '2026-10-19'},
      quality: 'ESTIMATED',
      reasons,
      currency: 'USD',
    });
  });

  it('wears no badge when an older API build sends no quality', () => {
    const store = create(
      performance([period({period: 3, bookTwrQuality: undefined, bookTwrReasons: null})])
    );

    expect(store.oneYear()?.headline).toBeNull();
  });

  it('has nothing to show when no window is measured for both', () => {
    const store = create(
      performance([period({period: 2, bookTwr: null}), period({period: 3, bookTwrFrom: null})])
    );

    expect(store.oneYear()).toBeNull();
    expect(store.threeMonths()).toBeNull();
    expect(store.hasFigures()).toBe(false);
  });

  it('does not count a 1W or 1M window as a card figure', () => {
    const store = create(performance([period({period: 0}), period({period: 1})]));

    expect(store.hasFigures()).toBe(false);
  });

  it('records a failed load', () => {
    const store = create(new HttpErrorResponse({status: HTTP_SERVER_ERROR, error: {}}));

    expect(store.status()).toBe('error');
    expect(store.errorMessage()).toBe('Failed to load the book against SPY.');
    expect(store.oneYear()).toBeNull();
    expect(store.hasFigures()).toBe(false);
  });

  it('reads the 3M period as the context row', () => {
    const store = create(
      performance([
        period({period: 2, bookTwr: -0.164, spyTwr: -0.023, bookTwrFrom: '2026-07-19'}),
        period({period: 3}),
      ])
    );

    expect(store.threeMonths()).toEqual({bookReturn: '-16.4%', benchmarkReturn: '-2.3%'});
  });

  it('has no 3M figure when that window was not measured for both', () => {
    const store = create(
      performance([
        period({period: 2, spyTwr: null, bookTwrFrom: '2026-07-19', bookTwrTo: '2026-10-19'}),
        period({period: 3}),
      ])
    );

    expect(store.threeMonths()).toBeNull();
  });

  it('has no 3M figure when SPY was not measured over the same dates as the book', () => {
    const store = create(
      performance([
        period({
          period: 2,
          bookTwr: -0.164,
          spyTwr: -0.023,
          delta: null,
          bookTwrFrom: '2026-07-19',
          bookTwrTo: '2026-10-19',
        }),
        period({period: 3}),
      ])
    );

    expect(store.threeMonths()).toBeNull();
  });

  describe('short brokerage history (1Y unmeasured, only 3M measured)', () => {
    // Production 2026-12-01: snapshots start 2026-07-01, so 1Y has no opening close and comes back with a
    // null book return; only 3M is measured.
    const shortHistory = () =>
      create(
        performance([
          period({period: 1, bookTwr: 0.02, spyTwr: 0.01, bookTwrFrom: '2026-11-01'}),
          period({
            period: 2,
            bookTwr: -0.164,
            spyTwr: -0.023,
            bookTwrFrom: '2026-09-01',
            bookTwrTo: '2026-12-01',
          }),
          period({period: 3, bookTwr: null, delta: null, bookTwrFrom: null, bookTwrTo: null}),
        ])
      );

    it('leaves the 12 months unmeasured instead of falling back to the 3M window', () => {
      const store = shortHistory();

      expect(store.oneYear()).toBeNull();
      expect(store.oneYearUnmeasured()).toBe(true);
      expect(store.sinceInception()).toBeNull();
    });

    it('keeps the 3M pair only as the context row, so the card still shows', () => {
      const store = shortHistory();

      expect(store.threeMonths()).toEqual({bookReturn: '-16.4%', benchmarkReturn: '-2.3%'});
      expect(store.hasFigures()).toBe(true);
    });
  });

  describe('since inception (issue 1575)', () => {
    it('reads the since-inception period from its own window, not the longest measured one', () => {
      const store = create(
        performance([
          period({period: 3}),
          period({period: 4, bookTwr: 0.2, spyTwr: 0.15, delta: 0.05, bookTwrFrom: '2026-07-01'}),
        ])
      );

      expect(store.sinceInceptionServed()).toBe(true);
      expect(store.sinceInception()?.from).toBe('2026-07-01');
      expect(store.sinceInception()?.bookReturn).toBe('+20.0%');
      expect(store.oneYear()?.from).toBe('2025-10-19');
    });

    it('has no since-inception row while the server serves no such period', () => {
      const store = create(performance([period({period: 3})]));

      expect(store.sinceInceptionServed()).toBe(false);
      expect(store.sinceInception()).toBeNull();
    });

    it('shows a window once when since inception and 3M cover the same dates', () => {
      // Snapshots start 2026-09-01 and today is 2026-12-01: 3M and since inception both open on the first close.
      const store = create(
        performance([
          period({
            period: 2,
            bookTwr: -0.164,
            spyTwr: -0.023,
            bookTwrFrom: '2026-09-01',
            bookTwrTo: '2026-12-01',
          }),
          period({period: 3, bookTwr: null, delta: null, bookTwrFrom: null, bookTwrTo: null}),
          period({
            period: 4,
            bookTwr: -0.164,
            spyTwr: -0.023,
            bookTwrFrom: '2026-09-01',
            bookTwrTo: '2026-12-01',
          }),
        ])
      );

      expect(store.sinceInception()?.from).toBe('2026-09-01');
      expect(store.sinceInception()?.bookReturn).toBe('-16.4%');
      expect(store.threeMonths()).toBeNull();
      expect(store.oneYear()).toBeNull();
      expect(store.oneYearUnmeasured()).toBe(true);
    });

    it('shows a window once when since inception and 1Y cover the same dates', () => {
      // History starts 2025-12-05; the 1Y start of 2025-12-01 snaps to that first close within 7 days.
      const store = create(
        performance([
          period({period: 2, bookTwr: -0.164, spyTwr: -0.023, bookTwrFrom: '2026-09-01'}),
          period({period: 3, bookTwrFrom: '2025-12-05', bookTwrTo: '2026-12-01'}),
          period({period: 4, bookTwrFrom: '2025-12-05', bookTwrTo: '2026-12-01'}),
        ])
      );

      expect(store.sinceInception()?.from).toBe('2025-12-05');
      expect(store.oneYear()).toBeNull();
      expect(store.oneYearUnmeasured()).toBe(false);
      expect(store.threeMonths()).toEqual({bookReturn: '-16.4%', benchmarkReturn: '-2.3%'});
    });

    it('keeps 1Y and since inception apart when their windows differ only in the end date', () => {
      const store = create(
        performance([
          period({period: 3, bookTwrFrom: '2025-12-05', bookTwrTo: '2026-11-30'}),
          period({period: 4, bookTwrFrom: '2025-12-05', bookTwrTo: '2026-12-01'}),
        ])
      );

      expect(store.oneYear()?.from).toBe('2025-12-05');
      expect(store.sinceInception()?.from).toBe('2025-12-05');
    });

    it('marks a served but unmeasured since-inception period as not measured', () => {
      const store = create(performance([period({period: 4, bookTwr: null})]));

      expect(store.sinceInceptionServed()).toBe(true);
      expect(store.sinceInception()).toBeNull();
    });
  });

  it('flags the sleeve the stored record marks as sustained underperformance in the rule window', () => {
    const store = create(performance([period({period: 3})]), {
      ...EMPTY_TRACK_RECORD,
      rows: [row({scope: 'Thesis', label: 'AAPL'}), row()],
    });

    expect(store.sustained()).toEqual({label: 'Equities'});
  });

  it('does not flag a row outside the rule window or one the job left unflagged', () => {
    const store = create(performance([period({period: 3})]), {
      ...EMPTY_TRACK_RECORD,
      rows: [
        row({window: 'OneYear'}),
        row({sustainedUnderperformance: false}),
        row({scope: 'Thesis'}),
      ],
    });

    expect(store.sustained()).toBeNull();
  });

  it('keeps the figures and drops only the flag when the track record cannot be read', () => {
    const store = create(
      performance([period({period: 3})]),
      new HttpErrorResponse({status: HTTP_SERVER_ERROR})
    );

    expect(store.status()).toBe('success');
    expect(store.oneYear()).not.toBeNull();
    expect(store.sustained()).toBeNull();
  });
});
