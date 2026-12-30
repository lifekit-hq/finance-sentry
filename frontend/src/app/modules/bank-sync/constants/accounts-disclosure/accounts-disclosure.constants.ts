/** localStorage key holding the per-institution open/closed choices this device made on Accounts. */
export const ACCOUNTS_OPEN_STORAGE_KEY = 'fns.accounts.institutionOpen';

/** The earlier key, a list of collapsed banking groups; read once so nobody's choice is lost. */
export const ACCOUNTS_COLLAPSED_STORAGE_KEY = 'fns.accounts.collapsedInstitutions';

/** The "Closed accounts" section's key in the same record; it follows no category, so it starts closed. */
export const CLOSED_ACCOUNTS_KEY = 'closed:accounts';

/**
 * A sleeve's performance panel is a disclosure row in the same record, closed until this device opens it
 * (it reads like a report, not like something to scan on every visit); the key follows `growth:<sleeve>`.
 */
export const GROWTH_KEY_PREFIX = 'growth:';
