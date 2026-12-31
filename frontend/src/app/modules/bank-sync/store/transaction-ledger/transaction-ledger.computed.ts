import {computed, type Signal} from '@angular/core';
import {type AsyncStatus} from '@lifekit-hq/core';
import {type Nullable} from '@lifekit-hq/ui';

import {
  type GlobalTransactionDto,
  type TransactionAccountOption,
  type TransactionType,
} from '../../models/transaction/transaction.model';
import {OutflowUtils} from '../../utils/outflow.utils';
import {type OutflowScope, type ScopedSpending} from './transaction-ledger.state';

const PCT_MAX = 100;

interface StateSignals {
  transactions: Signal<GlobalTransactionDto[]>;
  totalCount: Signal<number>;
  hasMore: Signal<boolean>;
  status: Signal<AsyncStatus>;
  spending: Signal<Nullable<ScopedSpending>>;
  accountId: Signal<Nullable<string>>;
  transactionType: Signal<Nullable<TransactionType>>;
  search: Signal<string>;
  categories: Signal<string[]>;
  from: Signal<Nullable<string>>;
  to: Signal<Nullable<string>>;
  accounts: Signal<TransactionAccountOption[]>;
  accountsLoaded: Signal<boolean>;
}

/** What the server is asked to filter by: a change re-queries the ledger from the first page. */
export interface LedgerFilter {
  accountId: Nullable<string>;
  transactionType: Nullable<TransactionType>;
  categories: string[];
  from: Nullable<string>;
  to: Nullable<string>;
  search: string;
}

export function transactionLedgerComputed(store: StateSignals) {
  const spendingScope = computed<OutflowScope>(() => ({
    accountId: store.accountId(),
    from: store.from(),
    to: store.to(),
  }));
  const scopedSpending = computed(() => {
    const spending = store.spending();
    return spending && OutflowUtils.sameScope(spending, spendingScope()) ? spending : null;
  });

  return {
    filter: computed<LedgerFilter>(() => ({
      accountId: store.accountId(),
      transactionType: store.transactionType(),
      categories: store.categories(),
      from: store.from(),
      to: store.to(),
      search: store.search().trim(),
    })),
    isEmpty: computed(() => store.status() === 'success' && store.transactions().length === 0),
    /** The accounts read answered none. False until it answers, so an empty period never flashes the connect prompt at someone who has accounts. */
    noAccounts: computed(() => store.accountsLoaded() && store.accounts().length === 0),
    hasActiveFilter: computed(
      () =>
        store.accountId() !== null ||
        store.transactionType() !== null ||
        store.search().trim() !== ''
    ),
    /** What the summary line is for: the account and dates the ledger is filtered to. */
    spendingScope,
    /** Out over the selected account and dates, or null while it is not known. */
    outflow: computed(() => {
      const spending = scopedSpending();
      return spending ? {amount: spending.outflow, currency: spending.currency} : null;
    }),
    /** Money in over the same account and dates, or null while it is not known. */
    inflow: computed(() => {
      const spending = scopedSpending();
      return spending ? {amount: spending.inflow, currency: spending.currency} : null;
    }),
    /** Each category's amount and share of that outflow, largest first; null while it is not known. */
    categorySpend: computed(() => {
      const spending = scopedSpending();
      if (!spending) {
        return null;
      }
      const total = spending.categories.reduce((sum, c) => sum + c.amount, 0);
      return spending.categories.map(c => ({
        category: c.category,
        amount: c.amount,
        currency: spending.currency,
        sharePct: total === 0 ? 0 : (c.amount / total) * PCT_MAX,
      }));
    }),
    /**
     * The rows the outflow does not count, as the server classified them for the same account and
     * dates; empty while that is not known, so no row is marked on a guess.
     */
    notSpendingIds: computed(() => new Set(scopedSpending()?.notSpendingIds ?? [])),
  };
}
