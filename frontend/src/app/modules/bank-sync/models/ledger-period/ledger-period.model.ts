export type LedgerPeriod = 'this-month' | 'last-month' | '3m';

export interface LedgerPeriodDates {
  from: string;
  to: string;
}

export interface LedgerPeriodOption {
  id: LedgerPeriod;
  label: string;
}

/** A month chip over the ledger: this month so far, or a whole earlier calendar month. */
export interface LedgerMonthChip extends LedgerPeriodDates {
  /** The month's short name ("Sept"). */
  label: string;
  /** Closes "Spent …" in the lead ("this month", "in July"). */
  phrase: string;
}
