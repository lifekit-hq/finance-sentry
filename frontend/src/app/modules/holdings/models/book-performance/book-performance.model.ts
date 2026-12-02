import {type Nullable} from '@lifekit-hq/ui';

import {
  type Headline,
  type HeadlineQuality,
  type HeadlineReason,
} from '../../../../shared/models/headline/headline.model';

/**
 * One lookback window of `GET /radar/book-performance` (the fields the investments tab reads): the brokerage
 * book's time-weighted return (M3) against SPY's adjusted-close return over the same dates (M9). Returns are
 * USD fractions; dates are ISO.
 */
export interface BookPerformancePeriod {
  /** The server's `BookPerformancePeriod` enum: 0 = 1W, 1 = 1M, 2 = 3M, 3 = 1Y, 4 = since inception (issue 1575). */
  period?: number;
  bookTwr: Nullable<number>;
  spyTwr: Nullable<number>;
  /** Book minus SPY; null unless SPY was measured over the book's own window. */
  delta: Nullable<number>;
  /** QQQ's adjusted-close return over the same window as `spyTwr`; null without a measured book window or QQQ bars. */
  qqqTwr?: Nullable<number>;
  qqqDelta?: Nullable<number>;
  bookTwrFrom?: Nullable<string>;
  bookTwrTo?: Nullable<string>;
  bookTwrReasons?: Nullable<HeadlineReason[]>;
  bookTwrQuality?: Nullable<HeadlineQuality>;
}

export interface BookPerformance {
  /**
   * In the order 1W, 1M, 3M, 1Y (then since inception once served); a period with no figure at all is left out,
   * and one whose book window was not measured carries a null `bookTwr`.
   */
  periods: BookPerformancePeriod[];
  asOf: string;
}

/** The book against SPY over one window both were measured over, from its first common day (P2). */
export interface BookVsSpy {
  from: string;
  bookReturn: string;
  benchmarkReturn: string;
  /** QQQ over the same dates as the book and SPY; null when it was not measured over them. */
  qqqReturn: Nullable<string>;
  /** The book TWR's quality, for its badge. */
  headline: Nullable<Headline>;
}

/** The book against SPY over the 3M period (P2), the card's context row, read on the same basis as `BookVsSpy`. */
export interface BookVsSpyShort {
  bookReturn: string;
  benchmarkReturn: string;
}

/** A book or sleeve the stored track record flags for sustained underperformance (money-semantics §10). */
export interface SustainedUnderperformance {
  label: string;
}
