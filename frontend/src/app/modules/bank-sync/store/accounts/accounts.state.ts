import {type Nullable} from '@lifekit-hq/ui';

import {type WealthSummaryResponse} from '../../../../shared/models/wealth/wealth.model';
import {type BankAccount} from '../../models/bank-account/bank-account.model';

export interface AccountsState {
  summary: Nullable<WealthSummaryResponse>;
  /**
   * Every account `GET /accounts` lists, retired ones included: the wealth summary leaves a closed account out, so
   * the "Closed accounts" section and the notes on live rows (card expiry, replaced card) read from here.
   */
  allAccounts: BankAccount[];
  /** Epoch ms of the last successful summary load; drives the offline "last synced" notice. */
  lastSyncedAt: Nullable<number>;
  /** Bumped after every successful disconnect so sibling stores (e.g. HoldingsStore) can react. */
  disconnectVersion: number;
  /**
   * Open (true) or closed (false) by key, for the disclosures this device toggled on Accounts: an
   * institution's hidden rows, a sleeve's performance panel and the closed accounts.
   */
  institutionOpen: Record<string, boolean>;
}

export const initialAccountsState: AccountsState = {
  summary: null,
  allAccounts: [],
  lastSyncedAt: null,
  disconnectVersion: 0,
  institutionOpen: {},
};
