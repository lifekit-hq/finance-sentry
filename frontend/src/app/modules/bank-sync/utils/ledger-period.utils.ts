import {formatDate} from '@angular/common';
import {type Nullable} from '@lifekit-hq/ui';

import {APP_LOCALE} from '../../../shared/constants/date/date.constants';
import {DateUtils} from '../../../shared/utils/date.utils';
import {LEDGER_PERIODS} from '../constants/ledger-period/ledger-period.constants';
import {
  type LedgerPeriod,
  type LedgerPeriodDates,
} from '../models/ledger-period/ledger-period.model';
import {DashboardRangeUtils} from './dashboard-range.utils';

/** The detail's merchant line counts this month and the two before it. */
const MERCHANT_MONTHS = 3;
const UTC = 'UTC';

export class LedgerPeriodUtils {
  /**
   * Inclusive `YYYY-MM-DD` bounds of a ledger period, UTC-anchored like the dashboard presets.
   * This month and 3M are the dashboard's MTD and 3M windows; last month is the previous
   * calendar month, first through last day.
   */
  public static dates(period: LedgerPeriod, now = new Date()): LedgerPeriodDates {
    if (period === 'last-month') {
      const first = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth() - 1, 1));
      const last = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), 0));
      return {from: DateUtils.isoDateUtc(first), to: DateUtils.isoDateUtc(last)};
    }
    const {from, to} = DashboardRangeUtils.windowDates(period === '3m' ? '3m' : 'mtd', now);
    return {from: from as string, to: to as string};
  }

  /** The period whose bounds equal the given date filter, or null for any other range. */
  public static match(
    from: Nullable<string>,
    to: Nullable<string>,
    now = new Date()
  ): Nullable<LedgerPeriod> {
    return (
      LEDGER_PERIODS.find(p => {
        const d = LedgerPeriodUtils.dates(p.id, now);
        return d.from === from && d.to === to;
      })?.id ?? null
    );
  }

  /**
   * The first day the detail's merchant line counts from: the first of the month two before this
   * one, or the first of the row's own month when the row is older, so the line always counts the
   * row itself.
   */
  public static merchantSince(rowDate: string, now = new Date()): string {
    const oldest = DateUtils.isoDateUtc(
      new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth() - (MERCHANT_MONTHS - 1), 1))
    );
    const rowMonth = LedgerPeriodUtils.calendarMonth(new Date(rowDate)).from;
    return rowMonth < oldest ? rowMonth : oldest;
  }

  /** Names where a count starts: "since October", with the year when it is not this year's. */
  public static sinceLabel(from: string, now = new Date()): string {
    const day = new Date(from);
    const format = day.getUTCFullYear() === now.getUTCFullYear() ? 'MMMM' : 'MMMM y';
    return `since ${formatDate(day, format, APP_LOCALE, UTC)}`;
  }

  /** The whole calendar month a date falls in, first through last day. */
  public static calendarMonth(day: Date): LedgerPeriodDates {
    const first = new Date(Date.UTC(day.getUTCFullYear(), day.getUTCMonth(), 1));
    const last = new Date(Date.UTC(day.getUTCFullYear(), day.getUTCMonth() + 1, 0));
    return {from: DateUtils.isoDateUtc(first), to: DateUtils.isoDateUtc(last)};
  }
}
