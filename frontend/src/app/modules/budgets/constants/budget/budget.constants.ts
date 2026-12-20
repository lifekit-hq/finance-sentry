/** A line within 10% of its estimate reads "Near limit". */
export const BUDGET_NEAR_LIMIT_PCT = 90;
/**
 * Lines identified by the counterparty's role, not by a stored transaction category: no category filter on the
 * ledger matches their spend, so they link nowhere.
 */
export const COUNTERPARTY_ROLE_LINES: readonly string[] = ['HOUSEHOLD', 'FAMILY_SUPPORT'];
export const BUDGETS_LOAD_ERROR_MESSAGE = 'Failed to load the monthly estimates.';
