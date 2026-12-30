import {type Nullable} from '@lifekit-hq/ui';

/** Outflow and top spending category of one account and date range, in the profile's base currency. */
export interface SpendingSummary {
  outflow: number;
  currency: string;
  /** Canonical category key; null when nothing was spent. */
  topCategory: Nullable<string>;
  /** Every category's spend over the same scope, in `currency`, largest first. */
  categories: SpendingCategory[];
  /** The scope's debits the outflow leaves out (own-account transfers, routing, investing). */
  notSpendingIds: string[];
}

export interface SpendingCategory {
  category: string;
  amount: number;
}
