import {patchState, type WritableStateSource} from '@ngrx/signals';
import {type Alert, type AlertFilter} from '@shared/models/alert/alert.model';

import {type AlertsState} from './alerts.state';

/**
 * The unread badge counts only open, unread alerts that need the owner (Error or Warning): a
 * resolved, already-read or informational row weighs nothing, as on the server.
 */
export function unreadWeight(alert: Alert | undefined): number {
  return alert && !alert.isRead && !alert.isResolved && alert.severity !== 'Info' ? 1 : 0;
}

export function alertsMethods(store: WritableStateSource<AlertsState>) {
  return {
    setData(alerts: Alert[], totalCount: number, unreadCount: number): void {
      patchState(store, {alerts, totalCount, unreadCount, exhausted: false});
    },
    /** Appends the next page; a row that moved into it since the last page is not shown twice. */
    appendData(alerts: Alert[], totalCount: number, unreadCount: number): void {
      patchState(store, (s: AlertsState) => {
        const loaded = new Set(s.alerts.map(a => a.id));
        const fresh = alerts.filter(a => !loaded.has(a.id));
        return {
          alerts: [...s.alerts, ...fresh],
          totalCount,
          unreadCount,
          exhausted: fresh.length === 0,
        };
      });
    },
    /** A reload whose query failed: its rows no longer match the filter on screen. */
    clearData(): void {
      patchState(store, {alerts: [], totalCount: 0, exhausted: false});
    },
    setUnreadCount(unreadCount: number): void {
      patchState(store, {unreadCount});
    },
    setFilter(filter: AlertFilter): void {
      patchState(store, {filter, exhausted: false});
    },
    setSearch(search: string): void {
      patchState(store, {search, exhausted: false});
    },
    markReadLocal(id: string): void {
      patchState(store, (s: AlertsState) => {
        const target = s.alerts.find(a => a.id === id);
        const unreadCount = Math.max(0, s.unreadCount - unreadWeight(target));
        if (s.filter === 'unread') {
          const alerts = s.alerts.filter(a => a.id !== id);
          return {
            alerts,
            unreadCount,
            totalCount: target && !target.isRead ? Math.max(0, s.totalCount - 1) : s.totalCount,
          };
        }
        return {alerts: s.alerts.map(a => (a.id === id ? {...a, isRead: true} : a)), unreadCount};
      });
    },
    markAllReadLocal(): void {
      patchState(store, (s: AlertsState) =>
        s.filter === 'unread'
          ? {alerts: [], totalCount: 0, unreadCount: 0, exhausted: false}
          : {alerts: s.alerts.map(a => ({...a, isRead: true})), unreadCount: 0}
      );
    },
    /** Puts a dismissed alert back where it was (Undo, or a dismissal the server refused). */
    restoreLocal(dismissed: Alert, index: number): void {
      patchState(store, (s: AlertsState) => {
        if (s.alerts.some(a => a.id === dismissed.id)) {
          return {};
        }
        const alerts = [...s.alerts];
        alerts.splice(Math.min(index, alerts.length), 0, dismissed);
        return {
          alerts,
          totalCount: s.totalCount + 1,
          unreadCount: s.unreadCount + unreadWeight(dismissed),
        };
      });
    },
    dismissLocal(id: string): void {
      patchState(store, (s: AlertsState) => {
        const alerts = s.alerts.filter(a => a.id !== id);
        return {
          alerts,
          totalCount: Math.max(0, s.totalCount - 1),
          unreadCount: Math.max(0, s.unreadCount - unreadWeight(s.alerts.find(a => a.id === id))),
        };
      });
    },
  };
}
