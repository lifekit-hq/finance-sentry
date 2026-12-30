import {type EstimateSource} from '../../models/budget/budget.model';

/** A line within 10% of its estimate reads "Near limit". */
export const BUDGET_NEAR_LIMIT_PCT = 90;
/**
 * Lines identified by the counterparty's role, not by a stored transaction category: no category filter on the
 * ledger matches their spend, so they link nowhere.
 */
export const COUNTERPARTY_ROLE_LINES: readonly string[] = ['HOUSEHOLD', 'FAMILY_SUPPORT'];
/** Where a line's estimate comes from, in the owner's words. */
export const BUDGET_SOURCE_LINE: Readonly<Record<EstimateSource, string>> = {
  history: 'A typical month for you',
  commitment: 'Fixed monthly charges',
  none: 'No estimate yet',
};
/** The same, short enough to sit beside a warning on a phone row; the detail says it in full. */
export const BUDGET_SOURCE_FACT: Readonly<Record<EstimateSource, string>> = {
  history: 'Typical month',
  commitment: 'Fixed charges',
  none: 'No estimate yet',
};
export const BUDGETS_LOAD_ERROR_MESSAGE = 'Failed to load the monthly estimates.';
