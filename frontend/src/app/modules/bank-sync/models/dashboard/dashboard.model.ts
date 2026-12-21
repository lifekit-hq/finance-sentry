import {type Nullable} from '@lifekit-hq/ui';

import {
  type HeadlineQuality,
  type MaybeHeadline,
} from '../../../../shared/models/headline/headline.model';

export type HistoryRange = '1w' | 'mtd' | '1m' | '3m' | 'ytd' | '1y' | 'all';

export interface NetWorthSnapshotDto {
  snapshotDate: string;
  bankingTotal: number;
  brokerageTotal: number;
  cryptoTotal: number;
  totalNetWorth: number;
  currency: string;
  /** Comma-separated sleeves ('banking','brokerage','crypto') carried forward because their
   * feed was stale that day — the value is estimated, not measured. Null when all fresh. */
  staleSleeves?: string | null;
  /** Cash / invested split of `totalNetWorth`: cash is every source's own cash, so cash, the two
   * sleeves' invested values and `otherInvested` add up to it. The three are null together on a
   * day with no split — before the backfill window, or a source that was stale at capture. Null
   * means "no split", never zero. */
  cashTotal?: Nullable<number>;
  brokerageInvested?: Nullable<number>;
  cryptoInvested?: Nullable<number>;
  /** Invested value of every source outside the three sleeves; null on a day with no split. */
  otherInvested?: Nullable<number>;
  /** The day's sources: the three sleeves, then any other source. A source the snapshot carried
   * forward or could not read carries `STALE_SOURCE` in `reasons`. Absent on an older API build. */
  sources?: Nullable<NetWorthSourceDto[]>;
}

/** One source's part of a history row: the figure counted for it, its health and typed reasons. */
export interface NetWorthSourceDto {
  sourceId: string;
  kind: string;
  /** In the row's currency; null only for a source outside the three sleeves whose read failed. */
  total: Nullable<number>;
  health: HeadlineQuality;
  reasons: string[];
}

/** A snapshot's cash / invested split, once all three parts are known. */
export interface NetWorthSplit {
  cash: number;
  brokerageInvested: number;
  cryptoInvested: number;
  /** Invested value of sources outside the three sleeves; zero on an older API build. */
  otherInvested: number;
  /** `brokerageInvested + cryptoInvested + otherInvested`. */
  invested: number;
}

/** An account or connection that entered or left the book inside the returned window. */
export interface NetWorthScopeChangeDto {
  source: string;
  kind: 'linked' | 'removed';
  /** ISO date (YYYY-MM-DD, UTC). */
  at: string;
}

export interface NetWorthHistoryResponse {
  snapshots: NetWorthSnapshotDto[];
  hasHistory: boolean;
  /** Absent from older API builds; treat as none. */
  scopeChanges?: NetWorthScopeChangeDto[];
  /** The window's change as a typed record: quality, reasons, and the withheld percent's why. */
  changeHeadline?: MaybeHeadline;
}

/** One calendar month's ("yyyy-MM") income and spending across every account currency. */
export interface MonthlyFlow {
  month: string;
  inflowUsd: number;
  outflowUsd: number;
}

export interface DashboardData {
  totalNetWorthUsd: number;
  accountCount: number;
  monthlyFlow: MonthlyFlow[];
  /**
   * Flow for exactly the days of a day-resolution window (1W, MTD, 1M, 3M, 1Y), still keyed by
   * month (so the first bucket is partial). Present only when the request carried `windowFrom`;
   * `monthlyFlow` stays the whole-month history.
   */
  windowFlow?: MonthlyFlow[];
  lastSyncTimestamp: Nullable<string>;
  /** Currency every `…Usd` figure is expressed in — the profile's base currency (the field names
   * keep their historical suffix). */
  baseCurrency?: string;
  /** The net worth as a typed record (finance-framework §3.6); its `quality` and `reasons` drive the
   * badge on the figure. Absent from older API builds. */
  netWorthHeadline?: MaybeHeadline;
}

/** One band of the net worth chart at the point shown: a segment of Home's "where it is" bar. */
export interface NetWorthAllocationRow {
  label: string;
  color: string;
  value: number;
  /** The accounts page that lists this band; null for a band no page lists on its own. */
  route: Nullable<string>;
}
