import {DateUtils} from '../../../shared/utils/date.utils';
import {DateRangeUtils, type DayWindowRange} from '../../../shared/utils/date-range.utils';
import {HISTORY_RANGE_MONTHS} from '../constants/dashboard/dashboard.constants';
import {type HistoryRange} from '../models/dashboard/dashboard.model';

const MONTHS_PER_YEAR = 12;

export class DashboardRangeUtils {
  /**
   * Ranges measured in days (1W, MTD, 1M, 3M, 1Y): their window starts on a UTC calendar day,
   * which the backend takes as `windowFrom`, instead of on a month boundary. It is the same day
   * the net worth change, chart and bridge start on (`DateRangeUtils.fromRelativeRange`), so
   * every Home figure for the range covers the same days.
   */
  public static isDayWindow(range: HistoryRange): range is DayWindowRange {
    return range === '1w' || range === 'mtd' || range === '1m' || range === '3m' || range === '1y';
  }

  /** `YYYY-MM-DD` the day-resolution range starts on (UTC); `undefined` for YTD and ALL. */
  public static windowFrom(range: HistoryRange, now = new Date()): string | undefined {
    return DashboardRangeUtils.isDayWindow(range)
      ? DateUtils.isoDateUtc(DateRangeUtils.dayWindowStart(range, now))
      : undefined;
  }

  /**
   * Calendar months a range spans, the in-progress month included. Year-to-date reaches back
   * to January (August → 8); a day-resolution range spans the month it starts in through the
   * current one (1 or 2 for 1W, MTD and 1M; 4 for 3M and 13 for 1Y unless today is the 1st).
   */
  public static windowMonths(range: HistoryRange, now = new Date()): number {
    if (DashboardRangeUtils.isDayWindow(range)) {
      const start = DateRangeUtils.dayWindowStart(range, now);
      return (
        (now.getUTCFullYear() - start.getUTCFullYear()) * MONTHS_PER_YEAR +
        (now.getUTCMonth() - start.getUTCMonth()) +
        1
      );
    }
    return range === 'ytd' ? now.getUTCMonth() + 1 : HISTORY_RANGE_MONTHS[range];
  }

  /**
   * Value for the backend's `months` parameter: how many COMPLETE months of history the charts
   * plot (the backend adds the in-progress one and clamps to at least 1). Year-to-date needs
   * the closed months since January.
   */
  public static months(range: HistoryRange, now = new Date()): number {
    return range === 'ytd' ? Math.max(now.getUTCMonth(), 1) : HISTORY_RANGE_MONTHS[range];
  }

  /** First `YYYY-MM` bucket inside the range's window (lexicographically comparable). */
  public static windowStartKey(range: HistoryRange, now = new Date()): string {
    const start = new Date(
      Date.UTC(
        now.getUTCFullYear(),
        now.getUTCMonth() - (DashboardRangeUtils.windowMonths(range, now) - 1),
        1
      )
    );
    return DateUtils.monthKeyUtc(start);
  }

  /**
   * Inclusive `YYYY-MM-DD` bounds of the range's window, matching what the dashboard tiles
   * total: for year-to-date, 1 January through the last day of the current month; for a
   * day-resolution range, its start day through today (UTC). `all` is unbounded, so it yields
   * no bounds.
   */
  public static windowDates(range: HistoryRange, now = new Date()): {from?: string; to?: string} {
    if (range === 'all') {
      return {};
    }
    if (DashboardRangeUtils.isDayWindow(range)) {
      return {
        from: DashboardRangeUtils.windowFrom(range, now),
        to: DateUtils.isoDateUtc(now),
      };
    }
    const monthEnd = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth() + 1, 0));
    return {
      from: `${DashboardRangeUtils.windowStartKey(range, now)}-01`,
      to: DateUtils.isoDateUtc(monthEnd),
    };
  }

  /** Inclusive `YYYY-MM-DD` bounds of one `YYYY-MM` calendar month (UTC). */
  public static monthDates(monthKey: string): {from: string; to: string} {
    const [year, month] = monthKey.split('-').map(Number);
    return {
      from: DateUtils.isoDateUtc(new Date(Date.UTC(year, month - 1, 1))),
      to: DateUtils.isoDateUtc(new Date(Date.UTC(year, month, 0))),
    };
  }

  /**
   * Query params that open the flow breakdown on the range's window: the same bounds the
   * other drill-downs carry, plus the `months` of history the dashboard loaded for it. `all`
   * has no lower bound, so only `to` is sent.
   */
  public static breakdownParams(
    range: HistoryRange,
    now = new Date()
  ): {from?: string; to: string; months: number} {
    const months = DashboardRangeUtils.months(range, now);
    if (range === 'all') {
      return {to: DateUtils.isoDateUtc(now), months};
    }
    // Month-based ranges run to month end; the breakdown stops at today, where the data does.
    return {
      from: DashboardRangeUtils.windowDates(range, now).from,
      to: DateUtils.isoDateUtc(now),
      months,
    };
  }
}
