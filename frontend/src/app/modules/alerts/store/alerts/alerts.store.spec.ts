import {TestBed} from '@angular/core/testing';
import {type Alert, type AlertFilter} from '@shared/models/alert/alert.model';
import {of} from 'rxjs';
import {beforeEach, describe, expect, it} from 'vitest';

import {AlertsService} from '../../services/alerts.service';
import {ALERTS_PAGE_SIZE} from './alerts.state';
import {AlertsStore} from './alerts.store';

const MAX_SCROLLS = 10;

const BASE_ALERT: Alert = {
  id: 'a',
  type: 'LowBalance',
  severity: 'Warning',
  title: 'Low balance',
  message: 'Balance dropped',
  referenceId: null,
  referenceLabel: null,
  isRead: false,
  isResolved: false,
  createdAt: '2026-10-01T09:00:00Z',
  resolvedAt: null,
  occurrenceCount: 1,
  lastOccurredAt: '2026-10-01T09:00:00Z',
};

function makeServer(count: number) {
  let rows: Alert[] = Array.from({length: count}, (_, i): Alert => ({...BASE_ALERT, id: `a${i}`}));
  const visible = (filter: AlertFilter) => rows.filter(a => filter !== 'unread' || !a.isRead);
  return {
    ids: (filter: AlertFilter) => visible(filter).map(a => a.id),
    service: {
      getAlerts: (filter: AlertFilter, page: number, pageSize: number) => {
        const all = visible(filter);
        return of({
          items: all.slice((page - 1) * pageSize, page * pageSize),
          totalCount: all.length,
          unreadCount: rows.filter(a => !a.isRead).length,
          page,
          pageSize,
          totalPages: Math.ceil(all.length / pageSize),
        });
      },
      getUnreadCount: () => of({count: rows.filter(a => !a.isRead).length}),
      markRead: (id: string) => {
        rows = rows.map(a => (a.id === id ? {...a, isRead: true} : a));
        return of(undefined);
      },
      dismiss: (id: string) => {
        rows = rows.filter(a => a.id !== id);
        return of(undefined);
      },
    },
  };
}

function open(server: ReturnType<typeof makeServer>, filter: AlertFilter) {
  TestBed.configureTestingModule({providers: [{provide: AlertsService, useValue: server.service}]});
  const store = TestBed.inject(AlertsStore);
  store.setFilter(filter);
  TestBed.tick();
  return store;
}

function rowOf(store: InstanceType<typeof AlertsStore>, id: string) {
  const row = store.alerts().find(a => a.id === id);
  if (!row) {
    throw new Error(`no listed row ${id}`);
  }
  return row;
}

function scrollToEnd(store: InstanceType<typeof AlertsStore>): void {
  for (let i = 0; i < MAX_SCROLLS && store.hasMore(); i++) {
    store.loadMore();
  }
}

describe('AlertsStore continuous paging', () => {
  beforeEach(() => TestBed.resetTestingModule());

  it('loads every other server row once when a row is dismissed between pages (All filter)', () => {
    const server = makeServer(2 * ALERTS_PAGE_SIZE);
    const store = open(server, 'all');
    expect(store.alerts()).toHaveLength(ALERTS_PAGE_SIZE);

    store.dismiss(rowOf(store, 'a3'));
    scrollToEnd(store);

    const ids = store.alerts().map(a => a.id);
    expect(ids).toEqual(server.ids('all').filter(id => id !== 'a3'));
    expect(store.hasMore()).toBe(false);
  });

  it('shows the dismissed row again on Undo and sends nothing to the server', () => {
    const server = makeServer(3);
    const store = open(server, 'all');

    store.dismiss(rowOf(store, 'a1'));
    expect(store.alerts().map(a => a.id)).toEqual(['a0', 'a2']);
    expect(store.undoDismiss('a1')).toBe(true);

    expect(store.alerts().map(a => a.id)).toEqual(['a0', 'a1', 'a2']);
    store.flushDismissals();
    expect(server.ids('all')).toEqual(['a0', 'a1', 'a2']);
  });

  it('removes the row on the server once the dismissal is flushed', () => {
    const server = makeServer(3);
    const store = open(server, 'all');

    store.dismiss(rowOf(store, 'a1'));
    store.flushDismissals();

    expect(server.ids('all')).toEqual(['a0', 'a2']);
  });

  it('loads every server row once after rows are marked read between pages (Unread filter)', () => {
    const server = makeServer(37);
    const store = open(server, 'unread');
    expect(store.alerts()).toHaveLength(ALERTS_PAGE_SIZE);

    store.markRead('a0');
    store.markRead('a1');
    store.markRead('a2');
    scrollToEnd(store);

    const ids = store.alerts().map(a => a.id);
    expect(ids).toEqual(server.ids('unread'));
    expect(new Set(ids).size).toBe(ids.length);
    expect(store.hasMore()).toBe(false);
  });
});
