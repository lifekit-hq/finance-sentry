import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {type AsyncStatus} from '@lifekit-hq/core';
import {type Alert, type AlertFilter} from '@shared/models/alert/alert.model';
import {of, Subject, throwError} from 'rxjs';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {type AlertsQuery} from '../../models/alert/alerts-query.model';
import {AlertsService} from '../../services/alerts.service';
import {ALERT_SEARCH_DEBOUNCE_MS, alertsEffects, alertsHooks} from './alerts.effects';
import {ALERTS_PAGE_SIZE} from './alerts.state';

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

const PAGE = {items: [], totalCount: 45, unreadCount: 7, page: 2, pageSize: 20, totalPages: 3};

function build() {
  return {
    query: signal<AlertsQuery>({filter: 'all', search: ''}),
    search: signal(''),
    filter: signal<AlertFilter>('all'),
    status: signal<AsyncStatus>('idle'),
    alerts: signal<Alert[]>([]),
    setSearch: vi.fn(),
    setData: vi.fn(),
    appendData: vi.fn(),
    clearData: vi.fn(),
    setAppendLoading: vi.fn(),
    setAppendSuccess: vi.fn(),
    setAppendError: vi.fn(),
    setAppendIdle: vi.fn(),
    setUnreadCount: vi.fn(),
    setLoading: vi.fn(),
    setSuccess: vi.fn(),
    setError: vi.fn(),
    markReadLocal: vi.fn(),
    markAllReadLocal: vi.fn(),
    dismissLocal: vi.fn(),
    restoreLocal: vi.fn(),
  };
}

describe('alertsEffects', () => {
  const api = {
    getAlerts: vi.fn(),
    getUnreadCount: vi.fn(),
    dismiss: vi.fn(),
  };

  beforeEach(() => {
    api.getAlerts.mockReset().mockReturnValue(of(PAGE));
    api.getUnreadCount.mockReset().mockReturnValue(of({count: 7}));
    api.dismiss.mockReset().mockReturnValue(of(undefined));
    TestBed.configureTestingModule({providers: [{provide: AlertsService, useValue: api}]});
  });

  it('load fetches the first page of the requested filter and search', () => {
    const store = build();
    TestBed.runInInjectionContext(() => {
      alertsEffects(store).load({filter: 'error', search: 'rent'});
    });

    expect(api.getAlerts).toHaveBeenCalledWith('error', 1, ALERTS_PAGE_SIZE, 'rent');
    expect(store.setLoading).toHaveBeenCalledOnce();
    expect(store.setData).toHaveBeenCalledWith([], 45, 7);
    expect(store.setSuccess).toHaveBeenCalledOnce();
    expect(store.setError).not.toHaveBeenCalled();
  });

  it('reload fetches the first page of the query on screen again', () => {
    const store = build();
    store.query.set({filter: 'unread', search: 'rent'});
    TestBed.runInInjectionContext(() => {
      alertsEffects(store).reload();
    });

    expect(api.getAlerts).toHaveBeenCalledWith('unread', 1, ALERTS_PAGE_SIZE, 'rent');
    expect(store.setLoading).toHaveBeenCalledOnce();
    expect(store.setSuccess).toHaveBeenCalledOnce();
  });

  it('load records an error and no data when the request fails', () => {
    api.getAlerts.mockReturnValue(throwError(() => new Error('boom')));
    const store = build();
    TestBed.runInInjectionContext(() => {
      alertsEffects(store).load({filter: 'all', search: ''});
    });

    expect(store.setError).toHaveBeenCalledWith(null);
    expect(store.clearData).toHaveBeenCalled();
    expect(store.setData).not.toHaveBeenCalled();
    expect(store.setSuccess).not.toHaveBeenCalled();
  });

  it('a failed reload of the query the rows belong to keeps the rows and records the error', () => {
    const store = build();
    store.query.set({filter: 'unread', search: 'rent'});
    TestBed.runInInjectionContext(() => {
      const effects = alertsEffects(store);
      effects.load({filter: 'unread', search: 'rent'});
      api.getAlerts.mockReturnValue(throwError(() => new Error('offline')));
      effects.reload();
    });

    expect(store.clearData).not.toHaveBeenCalled();
    expect(store.setError).toHaveBeenCalledWith(null);
  });

  it('a failed load of another query than the rows belong to drops the rows', () => {
    const store = build();
    TestBed.runInInjectionContext(() => {
      const effects = alertsEffects(store);
      effects.load({filter: 'all', search: ''});
      api.getAlerts.mockReturnValue(throwError(() => new Error('boom')));
      effects.load({filter: 'unread', search: ''});
    });

    expect(store.clearData).toHaveBeenCalledOnce();
    expect(store.setError).toHaveBeenCalledWith(null);
  });

  it('the hook refetches whenever the query signal changes', () => {
    const store = build();
    const query = signal<AlertsQuery>({filter: 'all', search: ''});
    TestBed.runInInjectionContext(() => {
      const effects = alertsEffects(store);
      alertsHooks({query, load: effects.load, loadUnreadCount: effects.loadUnreadCount});
    });
    TestBed.tick();
    expect(api.getAlerts).toHaveBeenLastCalledWith('all', 1, ALERTS_PAGE_SIZE, '');

    query.set({filter: 'unread', search: ''});
    TestBed.tick();
    expect(api.getAlerts).toHaveBeenLastCalledWith('unread', 1, ALERTS_PAGE_SIZE, '');
    expect(api.getAlerts).toHaveBeenCalledTimes(2);
  });

  it('loadMore appends the page after the loaded ones under its own status', () => {
    const store = build();
    store.filter.set('error');
    store.alerts.set(
      Array.from({length: 2 * ALERTS_PAGE_SIZE}, (_, i): Alert => ({...BASE_ALERT, id: `a${i}`}))
    );
    TestBed.runInInjectionContext(() => alertsEffects(store).loadMore());

    expect(api.getAlerts).toHaveBeenCalledWith('error', 3, ALERTS_PAGE_SIZE, '');
    expect(store.setAppendLoading).toHaveBeenCalledOnce();
    expect(store.appendData).toHaveBeenCalledWith([], 45, 7);
    expect(store.setAppendSuccess).toHaveBeenCalledOnce();
    expect(store.setLoading).not.toHaveBeenCalled();
  });

  it('loadMore waits while the first page is loading', () => {
    const store = build();
    store.status.set('loading');
    TestBed.runInInjectionContext(() => alertsEffects(store).loadMore());

    expect(api.getAlerts).not.toHaveBeenCalled();
    expect(store.setAppendLoading).not.toHaveBeenCalled();
  });

  it('a new first page drops the next page still in flight', () => {
    const stalePage = new Subject<unknown>();
    api.getAlerts.mockReturnValueOnce(stalePage).mockReturnValueOnce(of(PAGE));
    const store = build();
    TestBed.runInInjectionContext(() => {
      const effects = alertsEffects(store);
      effects.loadMore();
      effects.load({filter: 'error', search: ''});
    });
    stalePage.next(PAGE);

    expect(store.appendData).not.toHaveBeenCalled();
    expect(store.setData).toHaveBeenCalledOnce();
    expect(store.setAppendIdle).toHaveBeenCalledOnce();
  });

  it('loadMore keeps the rows and flags only the append on failure', () => {
    api.getAlerts.mockReturnValue(throwError(() => new Error('boom')));
    const store = build();
    TestBed.runInInjectionContext(() => alertsEffects(store).loadMore());

    expect(store.setAppendError).toHaveBeenCalledWith(null);
    expect(store.setError).not.toHaveBeenCalled();
    expect(store.clearData).not.toHaveBeenCalled();
  });
});

describe('alertsEffects.applySearch', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({providers: [{provide: AlertsService, useValue: {}}]});
  });

  afterEach(() => vi.useRealTimers());

  it('writes the box to the store once typing pauses', () => {
    const store = build();
    const box = signal('');
    TestBed.runInInjectionContext(() => alertsEffects(store).applySearch(box));
    TestBed.tick();

    box.set('re');
    TestBed.tick();
    box.set('rent');
    TestBed.tick();
    vi.advanceTimersByTime(ALERT_SEARCH_DEBOUNCE_MS);

    expect(store.setSearch).toHaveBeenCalledExactlyOnceWith('rent');
  });

  it('ignores a box that only differs from the store by whitespace', () => {
    const store = build();
    store.search.set('rent');
    const box = signal('rent');
    TestBed.runInInjectionContext(() => alertsEffects(store).applySearch(box));
    TestBed.tick();
    box.set('rent ');
    TestBed.tick();
    vi.advanceTimersByTime(ALERT_SEARCH_DEBOUNCE_MS);

    expect(store.setSearch).not.toHaveBeenCalled();
  });
});

// FIS-124: Dismiss shows Undo, so a dismissal reaches the server only once Undo is no longer open.
describe('alertsEffects dismissals', () => {
  const api = {getAlerts: vi.fn(), getUnreadCount: vi.fn(), dismiss: vi.fn()};
  const ALERT = {...BASE_ALERT, id: 'dup'};
  const OTHER = {...BASE_ALERT, id: 'sync'};

  beforeEach(() => {
    api.getAlerts.mockReset().mockReturnValue(of(PAGE));
    api.dismiss.mockReset().mockReturnValue(of(undefined));
    TestBed.configureTestingModule({providers: [{provide: AlertsService, useValue: api}]});
  });

  function setup() {
    const store = build();
    store.alerts.set([OTHER, ALERT]);
    const effects = TestBed.runInInjectionContext(() => alertsEffects(store));
    return {store, effects};
  }

  it('hides the alert at once without telling the server', () => {
    const {store, effects} = setup();

    effects.dismiss(ALERT);

    expect(store.dismissLocal).toHaveBeenCalledWith('dup');
    expect(api.dismiss).not.toHaveBeenCalled();
  });

  it('puts the alert back where it was on Undo, with no server call', () => {
    const {store, effects} = setup();
    effects.dismiss(ALERT);

    expect(effects.undoDismiss('dup')).toBe(true);

    expect(store.restoreLocal).toHaveBeenCalledWith(ALERT, 1);
    effects.flushDismissals();
    expect(api.dismiss).not.toHaveBeenCalled();
  });

  it('cannot undo what was never dismissed or was already sent', () => {
    const {effects} = setup();
    effects.dismiss(ALERT);
    effects.flushDismissals();

    expect(effects.undoDismiss('dup')).toBe(false);
    expect(effects.undoDismiss('missing')).toBe(false);
  });

  it('sends each open dismissal once when flushed', () => {
    const {effects} = setup();
    effects.dismiss(ALERT);
    effects.dismiss(OTHER);

    effects.flushDismissals();
    effects.flushDismissals();

    expect(api.dismiss.mock.calls.map(call => call[0])).toEqual(['dup', 'sync']);
  });

  it('brings the alert back when the server refuses the dismissal', () => {
    api.dismiss.mockReturnValue(throwError(() => new Error('boom')));
    const {store, effects} = setup();
    effects.dismiss(ALERT);

    effects.flushDismissals();

    expect(store.restoreLocal).toHaveBeenCalledWith(ALERT, 1);
  });

  it('keeps a dismissed alert out of a reload the server has not heard of yet, and out of its counts', () => {
    api.getAlerts.mockReturnValue(
      of({...PAGE, items: [OTHER, ALERT], totalCount: 2, unreadCount: 2})
    );
    const {store, effects} = setup();
    effects.load({filter: 'all', search: ''});
    effects.dismiss(ALERT);
    store.setData.mockClear();

    effects.load({filter: 'all', search: ''});

    expect(store.setData).toHaveBeenCalledWith([OTHER], 1, 1);
  });

  it('asks for the page that follows the rows the server counts, hidden ones included', () => {
    const {store, effects} = setup();
    store.alerts.set(
      Array.from({length: ALERTS_PAGE_SIZE}, (_, i) => ({...BASE_ALERT, id: `r${i}`}))
    );
    effects.dismiss(store.alerts()[3]);
    store.alerts.update(rows => rows.filter(r => r.id !== 'r3'));

    effects.loadMore();

    expect(api.getAlerts).toHaveBeenCalledWith('all', 2, ALERTS_PAGE_SIZE, '');
  });

  it('tells the server first when the query changes, as the hidden rows belong to the old one', () => {
    const {effects} = setup();
    effects.dismiss(ALERT);

    effects.load({filter: 'unread', search: ''});

    expect(api.dismiss).toHaveBeenCalledWith('dup');
  });

  it('keeps a flushed alert out of the reload until the server has deleted it', () => {
    const answer = new Subject<void>();
    api.dismiss.mockReturnValue(answer);
    api.getAlerts.mockReturnValue(
      of({...PAGE, items: [OTHER, ALERT], totalCount: 2, unreadCount: 2})
    );
    const {store, effects} = setup();
    effects.load({filter: 'all', search: ''});
    effects.dismiss(ALERT);
    store.setData.mockClear();

    effects.load({filter: 'unread', search: ''});

    expect(store.setData).toHaveBeenCalledWith([OTHER], 1, 1);
  });

  it('sends the delete at once for an alert the list no longer holds, and offers no Undo', () => {
    const {store, effects} = setup();
    const gone = {...BASE_ALERT, id: 'read-away'};

    expect(effects.dismiss(gone)).toBe(false);

    expect(api.dismiss).toHaveBeenCalledWith('read-away');
    expect(store.dismissLocal).not.toHaveBeenCalled();
    expect(effects.undoDismiss('read-away')).toBe(false);
  });

  it('marks each alert read even while an earlier read is still in flight', () => {
    const first = new Subject<void>();
    const markRead = vi.fn().mockReturnValueOnce(first).mockReturnValueOnce(of(undefined));
    TestBed.overrideProvider(AlertsService, {useValue: {...api, markRead}});
    const {store, effects} = setup();

    effects.markRead('dup');
    effects.markRead('sync');

    expect(markRead.mock.calls.map(call => call[0])).toEqual(['dup', 'sync']);
    expect(store.markReadLocal).toHaveBeenCalledWith('sync');
  });

  it("puts back the store's own row on Undo, not the stale copy the detail held", () => {
    const {store, effects} = setup();
    store.alerts.set([OTHER, {...ALERT, isRead: true}]);

    effects.dismiss({...ALERT, isRead: false});
    effects.undoDismiss('dup');

    expect(store.restoreLocal).toHaveBeenCalledWith({...ALERT, isRead: true}, 1);
  });

  it('offers Undo for a listed alert', () => {
    const {effects} = setup();

    expect(effects.dismiss(ALERT)).toBe(true);
  });
});
