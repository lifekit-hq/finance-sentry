import {computed, type Signal} from '@angular/core';
import {type Nullable} from '@lifekit-hq/ui';

import {PercentUtils} from '../../../../shared/utils/percent.utils';
import {
  BOOK_PERFORMANCE_ONE_YEAR,
  BOOK_PERFORMANCE_SINCE_INCEPTION,
  BOOK_PERFORMANCE_THREE_MONTHS,
  BOOK_TWR_CURRENCY,
  BOOK_TWR_METHOD,
  BOOK_TWR_SCOPE,
  PERCENT_POINTS,
  RETURN_PERCENT_DIGITS,
  SUSTAINED_FLAG_SCOPES,
} from '../../constants/book-performance/book-performance.constants';
import {
  type BookPerformance,
  type BookPerformancePeriod,
  type BookVsSpy,
  type BookVsSpyShort,
  type SustainedUnderperformance,
} from '../../models/book-performance/book-performance.model';
import {type TrackRecord} from '../../models/book-performance/track-record.model';

interface StateSignals {
  performance: Signal<Nullable<BookPerformance>>;
  trackRecord: Signal<Nullable<TrackRecord>>;
}

type MeasuredPeriod = BookPerformancePeriod & {
  bookTwr: number;
  spyTwr: number;
  delta: number;
  bookTwrFrom: string;
  bookTwrTo: string;
};

/** The book and SPY were measured over the same dates: both returns, the delta and the book window are present. */
function isMeasured(period: BookPerformancePeriod | undefined): period is MeasuredPeriod {
  return (
    period?.bookTwr != null &&
    period.spyTwr != null &&
    period.delta != null &&
    !!period.bookTwrFrom &&
    !!period.bookTwrTo
  );
}

function signedPercent(fraction: number): string {
  return PercentUtils.signed(fraction * PERCENT_POINTS, RETURN_PERCENT_DIGITS);
}

/** Both periods were measured over the same dates, so their rows would read the same pair. */
function sameWindow(a: MeasuredPeriod, b: Nullable<MeasuredPeriod>): boolean {
  return !!b && a.bookTwrFrom === b.bookTwrFrom && a.bookTwrTo === b.bookTwrTo;
}

/** One headline window's figures (P2), or null when that period was not measured for both. */
function toBookVsSpy(period: Nullable<MeasuredPeriod>): Nullable<BookVsSpy> {
  if (!period) {
    return null;
  }
  return {
    from: period.bookTwrFrom,
    bookReturn: signedPercent(period.bookTwr),
    benchmarkReturn: signedPercent(period.spyTwr),
    qqqReturn: period.qqqTwr == null ? null : signedPercent(period.qqqTwr),
    headline: period.bookTwrQuality
      ? {
          amount: null,
          percent: period.bookTwr * PERCENT_POINTS,
          method: BOOK_TWR_METHOD,
          scope: BOOK_TWR_SCOPE,
          window: {from: period.bookTwrFrom, to: period.bookTwrTo},
          quality: period.bookTwrQuality,
          reasons: period.bookTwrReasons ?? [],
          currency: BOOK_TWR_CURRENCY,
        }
      : null,
  };
}

export function bookPerformanceComputed(store: StateSignals) {
  const periodOf = (id: number) => store.performance()?.periods.find(p => p.period === id);
  const measuredOf = (id: number): Nullable<MeasuredPeriod> => {
    const period = periodOf(id);
    return isMeasured(period) ? period : null;
  };
  const inceptionPeriod = computed(() => measuredOf(BOOK_PERFORMANCE_SINCE_INCEPTION));
  const oneYearPeriod = computed(() => measuredOf(BOOK_PERFORMANCE_ONE_YEAR));
  const sinceInception = computed(() => toBookVsSpy(inceptionPeriod()));
  const oneYear = computed(() => {
    const period = oneYearPeriod();
    return period && sameWindow(period, inceptionPeriod()) ? null : toBookVsSpy(period);
  });
  const threeMonths = computed<Nullable<BookVsSpyShort>>(() => {
    const period = measuredOf(BOOK_PERFORMANCE_THREE_MONTHS);
    if (!period || sameWindow(period, inceptionPeriod()) || sameWindow(period, oneYearPeriod())) {
      return null;
    }
    return {
      bookReturn: signedPercent(period.bookTwr),
      benchmarkReturn: signedPercent(period.spyTwr),
    };
  });
  return {
    /**
     * The rolling 12 months (the 1Y period), the model's first headline window; null while it was not measured
     * for both, which the card says rather than showing a shorter window in its place, and null when it covers
     * the same dates as since inception, which then shows that window once.
     */
    oneYear,
    /** The 1Y period was not measured for both, so the card says so instead of showing a 12-month row. */
    oneYearUnmeasured: computed(() => oneYearPeriod() == null),
    /** Since inception, the model's other headline window; null until the server serves and measures it (issue 1575). */
    sinceInception,
    /** Whether the server served a since-inception period at all, so the card can say it is not measured yet. */
    sinceInceptionServed: computed(() => periodOf(BOOK_PERFORMANCE_SINCE_INCEPTION) != null),
    /**
     * The 3M period's pair of returns, a context row only; null when 3M was not measured for both, or when a
     * headline window covers the same dates.
     */
    threeMonths,
    /** Any of the card's windows has figures; with none the card stays out of the way. */
    hasFigures: computed(() => !!(oneYear() ?? sinceInception() ?? threeMonths())),
    /**
     * The first book or sleeve row of the rule window the weekly job flagged (money-semantics §10); the
     * flag is read as stored, never recomputed. Null when none is flagged or the record was not read.
     */
    sustained: computed<Nullable<SustainedUnderperformance>>(() => {
      const record = store.trackRecord();
      const row = record?.rows.find(
        r =>
          r.sustainedUnderperformance &&
          SUSTAINED_FLAG_SCOPES.includes(r.scope) &&
          r.window === record.rule.window
      );
      return row ? {label: row.label} : null;
    }),
  };
}
