/** Where a line's estimate comes from. `none` is spend with no estimate yet. */
export type EstimateSource = 'history' | 'commitment' | 'none';

/** Why a month was left out of the history the estimates learn from. */
export type SkippedMonthReason = 'excluded' | 'coverage-gap';

export interface BudgetSummaryItem {
  category: string;
  categoryLabel: string;
  estimate: number | null;
  source: EstimateSource;
  spent: number;
  remaining: number;
  isOverBudget: boolean;
  currency: string;
  paceRatio: number;
  projectedMonthEndSpend: number;
  isOffPace: boolean;
  expectedMonthEnd: number;
}

export interface SkippedEstimateMonth {
  /** "yyyy-MM" */
  month: string;
  reason: SkippedMonthReason;
}

export interface BudgetSummaryResponse {
  year: number;
  month: number;
  items: BudgetSummaryItem[];
  totalEstimate: number;
  totalSpent: number;
  expectedMonthEnd: number;
  hasEnoughHistory: boolean;
  historyMonthsUsed: number;
  minHistoryMonths: number;
  skippedMonths: SkippedEstimateMonth[];
  /** A coverage hole touches this month: its spend is only what reached the app (absent on older responses). */
  spendIncomplete?: boolean;
}
