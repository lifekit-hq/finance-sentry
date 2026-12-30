import {describe, expect, it} from 'vitest';

import {LedgerPeriodUtils} from './ledger-period.utils';

describe('LedgerPeriodUtils', () => {
  const now = new Date('2026-08-12T10:00:00.000Z');

  describe('dates', () => {
    it('this month runs from the 1st through today (UTC)', () => {
      expect(LedgerPeriodUtils.dates('this-month', now)).toEqual({
        from: '2026-08-01',
        to: '2026-08-12',
      });
    });

    it('this month on the 1st is a single day', () => {
      expect(LedgerPeriodUtils.dates('this-month', new Date('2026-10-01T00:00:00.000Z'))).toEqual({
        from: '2026-10-01',
        to: '2026-10-01',
      });
    });

    it('anchors in UTC, not the viewer zone, at a month boundary', () => {
      // 23:30 on Aug 31 in UTC-5 is already Sep 1 in UTC.
      expect(LedgerPeriodUtils.dates('this-month', new Date('2026-09-01T04:30:00.000Z'))).toEqual({
        from: '2026-09-01',
        to: '2026-09-01',
      });
    });

    it('last month is the whole previous calendar month', () => {
      expect(LedgerPeriodUtils.dates('last-month', now)).toEqual({
        from: '2026-07-01',
        to: '2026-07-31',
      });
    });

    it('last month ends on Feb 28 / 29 correctly', () => {
      expect(LedgerPeriodUtils.dates('last-month', new Date('2026-03-31T00:00:00.000Z'))).toEqual({
        from: '2026-02-01',
        to: '2026-02-28',
      });
      expect(LedgerPeriodUtils.dates('last-month', new Date('2028-03-01T00:00:00.000Z'))).toEqual({
        from: '2028-02-01',
        to: '2028-02-29',
      });
    });

    it('last month in January is December of the previous year', () => {
      expect(LedgerPeriodUtils.dates('last-month', new Date('2027-01-03T00:00:00.000Z'))).toEqual({
        from: '2026-12-01',
        to: '2026-12-31',
      });
    });

    it('3M is the dashboard 3M window: the same day three months back through today', () => {
      expect(LedgerPeriodUtils.dates('3m', now)).toEqual({from: '2026-05-12', to: '2026-08-12'});
    });

    it('3M spans the year boundary', () => {
      expect(LedgerPeriodUtils.dates('3m', new Date('2027-01-15T00:00:00.000Z'))).toEqual({
        from: '2026-10-15',
        to: '2027-01-15',
      });
    });
  });

  describe('match', () => {
    it('finds the period whose bounds equal the filter', () => {
      expect(LedgerPeriodUtils.match('2026-08-01', '2026-08-12', now)).toBe('this-month');
      expect(LedgerPeriodUtils.match('2026-07-01', '2026-07-31', now)).toBe('last-month');
      expect(LedgerPeriodUtils.match('2026-05-12', '2026-08-12', now)).toBe('3m');
    });

    it('is null for a custom or partial range and for no range', () => {
      expect(LedgerPeriodUtils.match('2026-08-02', '2026-08-12', now)).toBeNull();
      expect(LedgerPeriodUtils.match('2026-08-01', null, now)).toBeNull();
      expect(LedgerPeriodUtils.match(null, null, now)).toBeNull();
    });
  });

  // FIS-153: the Transactions chips are this month and the two calendar months before it.
  describe('monthChips', () => {
    it('offers this month so far, then the two whole months before it', () => {
      expect(LedgerPeriodUtils.monthChips(now)).toEqual([
        {label: 'Aug', from: '2026-08-01', to: '2026-08-12', phrase: 'this month'},
        {label: 'Jul', from: '2026-07-01', to: '2026-07-31', phrase: 'last month'},
        {label: 'Jun', from: '2026-06-01', to: '2026-06-30', phrase: 'in June'},
      ]);
    });

    it('reaches back across a new year', () => {
      const chips = LedgerPeriodUtils.monthChips(new Date('2027-01-05T09:00:00.000Z'));

      expect(chips.map(c => [c.from, c.to])).toEqual([
        ['2027-01-01', '2027-01-05'],
        ['2026-12-01', '2026-12-31'],
        ['2026-11-01', '2026-11-30'],
      ]);
    });
  });

  describe('merchantSince', () => {
    it('counts from the oldest month chip for a row inside the chips', () => {
      expect(LedgerPeriodUtils.merchantSince('2026-08-03', now)).toBe('2026-06-01');
      expect(LedgerPeriodUtils.merchantSince('2026-06-30T18:00:00Z', now)).toBe('2026-06-01');
    });

    it('counts from the month of the row when the row is older', () => {
      expect(LedgerPeriodUtils.merchantSince('2026-02-14T09:12:00Z', now)).toBe('2026-02-01');
    });

    it('reaches back across a new year', () => {
      expect(
        LedgerPeriodUtils.merchantSince('2027-01-04', new Date('2027-01-05T09:00:00.000Z'))
      ).toBe('2026-11-01');
    });
  });

  describe('sinceLabel', () => {
    it('names the month, and the year only when it is not this one', () => {
      expect(LedgerPeriodUtils.sinceLabel('2026-06-01', now)).toBe('since June');
      expect(LedgerPeriodUtils.sinceLabel('2025-11-01', now)).toBe('since November 2025');
    });
  });
});
