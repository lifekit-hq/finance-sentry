import {inject, type Signal} from '@angular/core';
import {type AsyncStatus, extractErrorCode} from '@lifekit-hq/core';
import {type Nullable, ToastService} from '@lifekit-hq/ui';
import {rxMethod} from '@ngrx/signals/rxjs-interop';
import {
  catchError,
  concatMap,
  debounceTime,
  distinctUntilChanged,
  EMPTY,
  exhaustMap,
  filter,
  of,
  pipe,
  startWith,
  Subject,
  switchMap,
  takeUntil,
  tap,
} from 'rxjs';

import {UNCATEGORIZED_KEY} from '../../../../shared/constants/category/category.constants';
import {CategoryStore} from '../../../../shared/store/categories/categories.store';
import {MerchantCategoryUtils} from '../../../../shared/utils/merchant-category.utils';
import {StoreErrorUtils} from '../../../../shared/utils/store-error.utils';
import {
  CATEGORY_AFFECTS_MONEY_FLOW,
  CATEGORY_CHANGE_FAILED_MESSAGE,
  CATEGORY_CHANGE_REFUSED_MESSAGE,
} from '../../constants/category-change/category-change.constants';
import {type MerchantSpend} from '../../models/dashboard/merchant-spend.model';
import {
  type GetAllTransactionsParams,
  type GlobalTransactionDto,
  type TransactionAccountOption,
  type TransactionType,
} from '../../models/transaction/transaction.model';
import {BankSyncService} from '../../services/bank-sync.service';
import {LedgerFilterUtils} from '../../utils/ledger-filter.utils';
import {OutflowUtils} from '../../utils/outflow.utils';
import {TransactionGroupUtils} from '../../utils/transaction-group.utils';
import {type LedgerFilter} from './transaction-ledger.computed';
import {
  type MerchantSpendRequest,
  type OutflowScope,
  PAGE_SIZE,
  type ScopedSpending,
} from './transaction-ledger.state';

export const SEARCH_DEBOUNCE_MS = 300;

interface EffectsStore {
  transactions: Signal<GlobalTransactionDto[]>;
  offset: Signal<number>;
  status: Signal<AsyncStatus>;
  filter: Signal<LedgerFilter>;
  rowsFilter: Signal<Nullable<LedgerFilter>>;
  accountId: Signal<Nullable<string>>;
  transactionType: Signal<Nullable<TransactionType>>;
  categories: Signal<string[]>;
  from: Signal<Nullable<string>>;
  to: Signal<Nullable<string>>;
  search: Signal<string>;
  setSearch: (search: string) => void;
  setAccounts: (accounts: TransactionAccountOption[]) => void;
  clearRows: () => void;
  setLoading: () => void;
  setSuccess: () => void;
  setTransactions: (
    transactions: GlobalTransactionDto[],
    totalCount: number,
    hasMore: boolean,
    rowsFilter: LedgerFilter
  ) => void;
  setRevalidating: (revalidating: boolean) => void;
  appendTransactions: (
    transactions: GlobalTransactionDto[],
    totalCount: number,
    hasMore: boolean
  ) => void;
  nextPage: () => void;
  setError: (errorCode: Nullable<string>) => void;
  setAppendLoading: () => void;
  setAppendSuccess: () => void;
  setAppendError: (errorCode: Nullable<string>) => void;
  setAppendIdle: () => void;
  setSpending: (spending: Nullable<ScopedSpending>) => void;
  setMerchantSpend: (transactionId: string, spend: Nullable<MerchantSpend>) => void;
  setTransactionCategory: (transactionId: string, category: string) => void;
}

/** A Change category step: `undo` files the row back where it was, so it offers no Undo of its own. */
interface CategoryMove {
  transactionId: string;
  category: string;
  undo?: boolean;
}

function pageParams(store: EffectsStore, offset: number): GetAllTransactionsParams {
  return {
    offset,
    limit: PAGE_SIZE,
    accountId: store.accountId() ?? undefined,
    transactionType: store.transactionType() ?? undefined,
    category: store.categories().length > 0 ? store.categories() : undefined,
    from: store.from() ?? undefined,
    to: store.to() ?? undefined,
    search: store.search().trim() || undefined,
  };
}

export function transactionLedgerEffects(store: EffectsStore) {
  const bankSyncService = inject(BankSyncService);
  const categoryStore = inject(CategoryStore);
  const toast = inject(ToastService);

  /** A category change moves amounts between the lead's categories, so the summary is read again. */
  const spendingChanged$ = new Subject<void>();

  const categoryLabel = (key: string): string =>
    categoryStore.labelMap()[key] ?? MerchantCategoryUtils.format(key);

  /**
   * The first page replaces the rows when it lands; until then the previous rows stay on screen
   * (the page keeps them, dimmed) so a filter change or refresh never blanks the list.
   */
  // A first page (a filter change, a refresh) drops any next page still in flight: it belongs to
  // the rows being replaced.
  const firstPageStarted$ = new Subject<void>();

  const rowsMatchFilter = (): boolean => LedgerFilterUtils.same(store.rowsFilter(), store.filter());

  const fetchFirstPage = rxMethod<void>(
    pipe(
      tap(() => {
        firstPageStarted$.next();
        store.setAppendIdle();
        if (!rowsMatchFilter()) {
          store.setRevalidating(false);
        }
        store.setLoading();
      }),
      switchMap(() => {
        const requested = store.filter();
        return bankSyncService.getAllTransactions(pageParams(store, 0)).pipe(
          tap(res => {
            store.setTransactions(res.items, res.totalCount, res.hasMore, requested);
            store.setAppendSuccess();
            store.setSuccess();
          }),
          StoreErrorUtils.catchAndSetError({
            setError: (code: Nullable<string>) => {
              if (!rowsMatchFilter()) {
                store.clearRows();
              }
              store.setError(code);
            },
          })
        );
      })
    )
  );

  /** Appends the next page under the rows on screen (the infinite list's paging contract). */
  const fetchNextPage = rxMethod<void>(
    pipe(
      filter(() => store.status() !== 'loading' && rowsMatchFilter()),
      tap(() => store.setAppendLoading()),
      exhaustMap(() =>
        bankSyncService.getAllTransactions(pageParams(store, store.offset() + PAGE_SIZE)).pipe(
          tap(res => {
            store.nextPage();
            store.appendTransactions(res.items, res.totalCount, res.hasMore);
            store.setAppendSuccess();
          }),
          StoreErrorUtils.catchAndSetError({
            setError: (code: Nullable<string>) => store.setAppendError(code),
          }),
          takeUntil(firstPageStarted$)
        )
      )
    )
  );

  /**
   * Files a row under another category of its group, then offers Undo, which files it back. Moves
   * run one after another, so an Undo never lands before the change it undoes.
   */
  const changeCategory = rxMethod<CategoryMove>(
    pipe(
      concatMap(move =>
        bankSyncService.recategorizeTransaction(move.transactionId, move.category).pipe(
          tap(result => {
            store.setTransactionCategory(move.transactionId, result.category);
            spendingChanged$.next();
            if (move.undo) {
              toast.show(`Back under ${categoryLabel(result.category)}`, 'info');
            } else if (result.changed) {
              const previous = result.previousCategory ?? UNCATEGORIZED_KEY;
              toast.show(`Filed under ${categoryLabel(result.category)}`, 'success', {
                action: {
                  label: 'Undo',
                  run: () =>
                    changeCategory({
                      transactionId: move.transactionId,
                      category: previous,
                      undo: true,
                    }),
                },
              });
            }
          }),
          catchError((error: unknown) => {
            toast.show(
              extractErrorCode(error) === CATEGORY_AFFECTS_MONEY_FLOW
                ? CATEGORY_CHANGE_REFUSED_MESSAGE
                : CATEGORY_CHANGE_FAILED_MESSAGE,
              'error'
            );
            return EMPTY;
          })
        )
      )
    )
  );

  const load = (): void => {
    fetchFirstPage();
  };

  return {
    load,
    /** Re-issues the failed first page. */
    retry: load,
    /** The account chips come from the accounts list; the filters alone cannot name them. */
    loadAccounts: rxMethod<void>(
      pipe(
        switchMap(() =>
          bankSyncService.getAccounts().pipe(
            catchError(() => of(null)),
            tap(accounts =>
              store.setAccounts(TransactionGroupUtils.toAccountOptions(accounts?.accounts ?? []))
            )
          )
        )
      )
    ),
    /**
     * Reads the lead's outflow, money in and categories for the account and dates on screen, and
     * again after a category change. The server answers in the base currency with transfers left
     * out, so every scope is one request; the search and category filters narrow the rows, not this
     * line.
     */
    watchSpendingScope: rxMethod<OutflowScope>(
      pipe(
        distinctUntilChanged(OutflowUtils.sameScope),
        switchMap(scope =>
          spendingChanged$.pipe(
            startWith(undefined),
            switchMap(() =>
              bankSyncService.getSpendingSummary(scope).pipe(
                tap(summary => store.setSpending({...scope, ...summary})),
                catchError(() => of(null))
              )
            )
          )
        )
      )
    ),
    /**
     * Reads the open detail's merchant line for the row it names; a new row drops the answer still
     * in flight for the last one. A failed read shows no line, as an empty answer does.
     */
    watchMerchantSpend: rxMethod<Nullable<MerchantSpendRequest>>(
      pipe(
        distinctUntilChanged(
          (a, b) => a?.transactionId === b?.transactionId && a?.from === b?.from
        ),
        switchMap(request =>
          request
            ? bankSyncService.getMerchantSpend(request.transactionId, request.from).pipe(
                catchError(() => of(null)),
                tap(spend => store.setMerchantSpend(request.transactionId, spend))
              )
            : EMPTY
        )
      )
    ),
    changeCategory,
    /** Asked by the infinite list when its end is in reach, and by its Try again. */
    loadMore: (): void => {
      fetchNextPage();
    },
    /** Follows the search box: debounced, then written to the `q` query param by `withUrlSync`. */
    applySearch: rxMethod<string>(
      pipe(
        debounceTime(SEARCH_DEBOUNCE_MS),
        filter(search => search.trim() !== store.search().trim()),
        tap(search => store.setSearch(search))
      )
    ),
    /**
     * Loads the ledger for the filters (synced from the query params by `withUrlSync`), again on
     * every change. The first emission is the page's first load.
     */
    watchFilter: rxMethod<LedgerFilter>(
      pipe(
        distinctUntilChanged((a, b) => LedgerFilterUtils.same(a, b)),
        tap(() => load())
      )
    ),
  };
}

interface HookStore {
  filter: Signal<LedgerFilter>;
  spendingScope: Signal<OutflowScope>;
  watchSpendingScope: (scope: Signal<OutflowScope>) => void;
  watchFilter: (filter: Signal<LedgerFilter>) => void;
  loadAccounts: () => void;
}

export function transactionLedgerHooks(store: HookStore): void {
  store.watchFilter(store.filter);
  store.watchSpendingScope(store.spendingScope);
  store.loadAccounts();
}
