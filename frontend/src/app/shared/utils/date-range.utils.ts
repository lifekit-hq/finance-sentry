import {DateUtils} from './date.utils';

export interface DateRange {
  from: string | null;
  to: string;
}

/** Windows measured in days: they start on a UTC calendar day rather than on a month boundary. */
export type DayWindowRange = '1w' | 'mtd' | '1m' | '3m' | '1y';

export type RelativeRange = DayWindowRange | 'ytd' | 'all';

const DAYS_IN_WEEK = 7;

/** How many months back a rolling window starts. */
const ROLLING_MONTHS: Record<'1m' | '3m' | '1y', number> = {'1m': 1, '3m': 3, '1y': 12};

export class DateRangeUtils {
  /**
   * First UTC calendar day of a day-resolution window, running through `now`'s day. Like the
   * rest of the dashboard it is anchored in UTC, not the viewer's zone.
   * - `1w`: the last seven days, today included.
   * - `mtd`: the first of the current month.
   * - `1m`, `3m`, `1y`: the same day one, three or twelve months ago, held to that month's
   *   last day (Mar 31 → Feb 28 for 1m, May 31 → Feb 28 for 3m).
   */
  public static dayWindowStart(range: DayWindowRange, now = new Date()): Date {
    const year = now.getUTCFullYear();
    const month = now.getUTCMonth();
    const day = now.getUTCDate();

    if (range === '1w') {
      return new Date(Date.UTC(year, month, day - (DAYS_IN_WEEK - 1)));
    }
    if (range === 'mtd') {
      return new Date(Date.UTC(year, month, 1));
    }
    const back = ROLLING_MONTHS[range];
    const lastDayOfStartMonth = new Date(Date.UTC(year, month - back + 1, 0)).getUTCDate();
    return new Date(Date.UTC(year, month - back, Math.min(day, lastDayOfStartMonth)));
  }

  public static fromRelativeRange(range: RelativeRange, now = new Date()): DateRange {
    const to = DateUtils.isoDateUtc(now);

    if (range === 'ytd') {
      return {from: `${now.getUTCFullYear()}-01-01`, to};
    }
    if (range === 'all') {
      return {from: null, to};
    }
    return {from: DateUtils.isoDateUtc(DateRangeUtils.dayWindowStart(range, now)), to};
  }

  public static toHttpParams(range: DateRange): Record<string, string> {
    return range.from ? {from: range.from, to: range.to} : {to: range.to};
  }
}
