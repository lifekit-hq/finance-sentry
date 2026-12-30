import {inject, type Signal} from '@angular/core';
import {type AsyncStatus} from '@lifekit-hq/core';
import {type Nullable} from '@lifekit-hq/ui';
import {rxMethod} from '@ngrx/signals/rxjs-interop';
import {
  type Alert,
  type AlertFilter,
  type AlertsPageResponse,
} from '@shared/models/alert/alert.model';
import {
  catchError,
  debounceTime,
  EMPTY,
  exhaustMap,
  filter,
  mergeMap,
  pipe,
  Subject,
  switchMap,
  takeUntil,
  tap,
} from 'rxjs';

import {type AlertsQuery} from '../../models/alert/alerts-query.model';
import {AlertsService} from '../../services/alerts.service';
import {unreadWeight} from './alerts.methods';
import {ALERTS_PAGE_SIZE} from './alerts.state';

export const ALERT_SEARCH_DEBOUNCE_MS = 300;

interface Hidden {
  alert: Alert;
  /** Where the row sat in the list; -1 for an alert the list no longer held. */
  index: number;
}

interface EffectsStore {
  query: Signal<AlertsQuery>;
  search: Signal<string>;
  filter: Signal<AlertFilter>;
  status: Signal<AsyncStatus>;
  alerts: Signal<Alert[]>;
  setSearch: (search: string) => void;
  setData: (alerts: Alert[], totalCount: number, unreadCount: number) => void;
  appendData: (alerts: Alert[], totalCount: number, unreadCount: number) => void;
  clearData: () => void;
  setAppendLoading: () => void;
  setAppendSuccess: () => void;
  setAppendError: (errorCode: Nullable<string>) => void;
  setAppendIdle: () => void;
  setUnreadCount: (n: number) => void;
  setLoading: () => void;
  setSuccess: () => void;
  setError: (errorCode: Nullable<string>) => void;
  markReadLocal: (id: string) => void;
  markAllReadLocal: () => void;
  dismissLocal: (id: string) => void;
  restoreLocal: (alert: Alert, index: number) => void;
}

export function alertsEffects(store: EffectsStore) {
  const api = inject(AlertsService);
  const firstPageStarted$ = new Subject<void>();
  let rowsQuery: Nullable<AlertsQuery> = null;
  /**
   * Dismissals the owner can still undo: the row is hidden at once and the server hears of it when
   * the page closes (`flushDismissals`), so Undo needs no server call. A page that reloads
   * meanwhile still gets these rows from the server; `shown` keeps them hidden. A new query tells
   * the server first, as the rows hidden belong to the old one.
   */
  const pendingDismissals = new Map<string, Hidden>();
  /** Dismissals sent and not yet answered: hidden until the delete lands, so a read cannot bring them back. */
  const sentDismissals = new Map<string, Hidden>();
  const hiddenRows = (): Hidden[] => [...pendingDismissals.values(), ...sentDismissals.values()];
  const isHidden = (id: string): boolean => pendingDismissals.has(id) || sentDismissals.has(id);
  /** A server page as the screen shows it: without the hidden rows, and counts that leave them out. */
  const shown = (res: AlertsPageResponse) => {
    const hidden = hiddenRows().map(h => h.alert);
    return {
      alerts: res.items.filter(a => !isHidden(a.id)),
      totalCount: Math.max(0, res.totalCount - hidden.length),
      unreadCount: Math.max(0, res.unreadCount - hidden.reduce((n, a) => n + unreadWeight(a), 0)),
    };
  };

  /** Deletes on the server; a refused delete brings a listed row back. */
  function send(id: string, hidden: Hidden): void {
    sentDismissals.set(id, hidden);
    api
      .dismiss(id)
      .pipe(
        tap(() => sentDismissals.delete(id)),
        catchError(() => {
          sentDismissals.delete(id);
          if (hidden.index >= 0) {
            store.restoreLocal(hidden.alert, hidden.index);
          }
          return EMPTY;
        })
      )
      .subscribe();
  }

  /** Tells the server about every dismissal still open to Undo. */
  function flushDismissals(): void {
    const open = [...pendingDismissals];
    pendingDismissals.clear();
    for (const [id, hidden] of open) {
      send(id, hidden);
    }
  }

  /** Loads the first page of a query; the rows on screen stay (dimmed) until it lands; a failure drops them only when they belong to another query. */
  const load = rxMethod<AlertsQuery>(
    pipe(
      tap(query => {
        if (rowsQuery?.filter !== query.filter || rowsQuery.search !== query.search) {
          flushDismissals();
        }
        firstPageStarted$.next();
        store.setAppendIdle();
        store.setLoading();
      }),
      switchMap(query =>
        api.getAlerts(query.filter, 1, ALERTS_PAGE_SIZE, query.search).pipe(
          tap(res => {
            rowsQuery = query;
            const page = shown(res);
            store.setData(page.alerts, page.totalCount, page.unreadCount);
            store.setAppendSuccess();
            store.setSuccess();
          }),
          catchError(() => {
            if (rowsQuery?.filter !== query.filter || rowsQuery.search !== query.search) {
              rowsQuery = null;
              store.clearData();
            }
            store.setError(null);
            return EMPTY;
          })
        )
      )
    )
  );

  return {
    load,
    /** Loads the query on screen again (pull to refresh); the rows stay until the first page lands. */
    reload: () => load(store.query()),
    /**
     * Appends the next page (the infinite list's paging contract): asked near the end and on retry.
     * The page follows the rows on screen, so a row removed locally is refilled, not skipped.
     */
    loadMore: rxMethod<void>(
      pipe(
        filter(() => store.status() !== 'loading'),
        tap(() => store.setAppendLoading()),
        exhaustMap(() =>
          api
            .getAlerts(
              store.filter(),
              Math.floor((store.alerts().length + hiddenRows().length) / ALERTS_PAGE_SIZE) + 1,
              ALERTS_PAGE_SIZE,
              store.search().trim()
            )
            .pipe(
              tap(res => {
                const page = shown(res);
                store.appendData(page.alerts, page.totalCount, page.unreadCount);
                store.setAppendSuccess();
              }),
              catchError(() => {
                store.setAppendError(null);
                return EMPTY;
              }),
              takeUntil(firstPageStarted$)
            )
        )
      )
    ),
    /** Follows the search box: debounced, then written to the state the list query reads. */
    applySearch: rxMethod<string>(
      pipe(
        debounceTime(ALERT_SEARCH_DEBOUNCE_MS),
        filter(search => search.trim() !== store.search().trim()),
        tap(search => store.setSearch(search))
      )
    ),
    loadUnreadCount: rxMethod<void>(
      pipe(
        switchMap(() =>
          api.getUnreadCount().pipe(
            tap(res => store.setUnreadCount(res.count)),
            catchError(() => EMPTY)
          )
        )
      )
    ),
    markRead: rxMethod<string>(
      pipe(
        mergeMap(id =>
          api.markRead(id).pipe(
            tap(() => store.markReadLocal(id)),
            catchError(() => EMPTY)
          )
        )
      )
    ),
    markAllRead: rxMethod<void>(
      pipe(
        exhaustMap(() =>
          api.markAllRead().pipe(
            tap(() => store.markAllReadLocal()),
            catchError(() => EMPTY)
          )
        )
      )
    ),
    /**
     * Hides the alert at once and returns true: Undo (`undoDismiss`) brings it back until the server
     * is told. An alert the list no longer holds (read under the Unread filter) cannot be undone
     * and is sent now; that returns false.
     */
    dismiss: (item: Alert): boolean => {
      const index = store.alerts().findIndex(a => a.id === item.id);
      if (index < 0) {
        send(item.id, {alert: item, index: -1});
        return false;
      }
      // The store's own row, not the handed copy: from the detail that copy predates the read.
      pendingDismissals.set(item.id, {alert: store.alerts()[index], index});
      store.dismissLocal(item.id);
      return true;
    },
    /** Returns false once the dismissal has reached the server and can no longer be undone. */
    undoDismiss: (id: string): boolean => {
      const pending = pendingDismissals.get(id);
      if (!pending) {
        return false;
      }
      pendingDismissals.delete(id);
      store.restoreLocal(pending.alert, pending.index);
      return true;
    },
    flushDismissals,
  };
}

interface HookStore {
  query: Signal<AlertsQuery>;
  load: (query: Signal<AlertsQuery>) => unknown;
  loadUnreadCount: () => void;
}

export function alertsHooks(store: HookStore): void {
  store.load(store.query);
  store.loadUnreadCount();
}
