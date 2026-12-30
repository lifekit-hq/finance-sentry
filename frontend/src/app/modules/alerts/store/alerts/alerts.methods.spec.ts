import {signalState} from '@ngrx/signals';
import {type Alert} from '@shared/models/alert/alert.model';
import {describe, expect, it} from 'vitest';

import {alertsMethods} from './alerts.methods';
import {initialAlertsState} from './alerts.state';

function makeAlert(overrides: Partial<Alert> = {}): Alert {
  return {
    id: 'a1',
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
    ...overrides,
  };
}

function setup(alerts: Alert[], unreadCount: number, overrides = {}) {
  const state = signalState({
    ...initialAlertsState,
    alerts,
    totalCount: alerts.length,
    unreadCount,
    ...overrides,
  });
  return {state, methods: alertsMethods(state)};
}

describe('alertsMethods', () => {
  it('setFilter reopens paging', () => {
    const {state, methods} = setup([], 0, {exhausted: true});
    methods.setFilter('error');
    expect(state.filter()).toBe('error');
    expect(state.exhausted()).toBe(false);
  });

  it('setSearch reopens paging', () => {
    const {state, methods} = setup([], 0, {exhausted: true});
    methods.setSearch('rent');
    expect(state.search()).toBe('rent');
    expect(state.exhausted()).toBe(false);
  });

  it('markReadLocal lowers the badge for an open unread alert', () => {
    const {state, methods} = setup([makeAlert({id: 'a'})], 5);
    methods.markReadLocal('a');
    expect(state.alerts()[0].isRead).toBe(true);
    expect(state.unreadCount()).toBe(4);
  });

  it('markReadLocal leaves the badge alone for a resolved alert (it was never counted)', () => {
    const {state, methods} = setup([makeAlert({id: 'a', isResolved: true})], 5);
    methods.markReadLocal('a');
    expect(state.alerts()[0].isRead).toBe(true);
    expect(state.unreadCount()).toBe(5);
  });

  it('markReadLocal drops the row from the Unread filter and shrinks the total', () => {
    const {state, methods} = setup([makeAlert({id: 'a'}), makeAlert({id: 'b'})], 2, {
      filter: 'unread',
    });
    methods.markReadLocal('a');
    expect(state.alerts().map(a => a.id)).toEqual(['b']);
    expect(state.totalCount()).toBe(1);
    expect(state.unreadCount()).toBe(1);
  });

  it('markAllReadLocal empties the Unread filter', () => {
    const {state, methods} = setup([makeAlert({id: 'a'}), makeAlert({id: 'b'})], 2, {
      filter: 'unread',
      exhausted: true,
    });
    methods.markAllReadLocal();
    expect(state.alerts()).toEqual([]);
    expect(state.totalCount()).toBe(0);
    expect(state.unreadCount()).toBe(0);
    expect(state.exhausted()).toBe(false);
  });

  it('markAllReadLocal keeps rows, marked read, on other filters', () => {
    const {state, methods} = setup([makeAlert({id: 'a'})], 1);
    methods.markAllReadLocal();
    expect(state.alerts().map(a => a.isRead)).toEqual([true]);
    expect(state.totalCount()).toBe(1);
  });

  it('dismissLocal drops the row and lowers the badge only for an open unread alert', () => {
    const {state, methods} = setup(
      [makeAlert({id: 'open'}), makeAlert({id: 'done', isResolved: true})],
      3
    );
    methods.dismissLocal('done');
    expect(state.alerts().map(a => a.id)).toEqual(['open']);
    expect(state.totalCount()).toBe(1);
    expect(state.unreadCount()).toBe(3);

    methods.dismissLocal('open');
    expect(state.unreadCount()).toBe(2);
  });

  it('restoreLocal puts a dismissed alert back at its place and raises the badge for a needs-you alert', () => {
    const {state, methods} = setup([makeAlert({id: 'a'}), makeAlert({id: 'c'})], 2);
    methods.dismissLocal('a');

    methods.restoreLocal(makeAlert({id: 'a'}), 0);

    expect(state.alerts().map(a => a.id)).toEqual(['a', 'c']);
    expect(state.totalCount()).toBe(2);
    expect(state.unreadCount()).toBe(2);
  });

  it('restoreLocal does not add an alert that is already listed', () => {
    const {state, methods} = setup([makeAlert({id: 'a'})], 1);

    methods.restoreLocal(makeAlert({id: 'a'}), 0);

    expect(state.alerts()).toHaveLength(1);
    expect(state.totalCount()).toBe(1);
  });

  it('the badge weighs only unread open Error and Warning alerts', () => {
    const {state, methods} = setup(
      [
        makeAlert({id: 'info', severity: 'Info'}),
        makeAlert({id: 'warn', severity: 'Warning'}),
        makeAlert({id: 'err', severity: 'Error'}),
      ],
      2
    );

    methods.dismissLocal('info');
    expect(state.unreadCount()).toBe(2);
    methods.dismissLocal('warn');
    expect(state.unreadCount()).toBe(1);
  });

  it('setData replaces the rows and reopens paging', () => {
    const {state, methods} = setup([makeAlert({id: 'old'})], 0, {exhausted: true});
    methods.setData([makeAlert({id: 'new'})], 9, 4);
    expect(state.alerts().map(a => a.id)).toEqual(['new']);
    expect(state.totalCount()).toBe(9);
    expect(state.unreadCount()).toBe(4);
    expect(state.exhausted()).toBe(false);
  });

  it('appendData adds the next page once, skipping a row already on screen', () => {
    const {state, methods} = setup([makeAlert({id: 'a'})], 1);
    methods.appendData([makeAlert({id: 'a'}), makeAlert({id: 'b'})], 30, 2);
    expect(state.alerts().map(a => a.id)).toEqual(['a', 'b']);
    expect(state.totalCount()).toBe(30);
    expect(state.unreadCount()).toBe(2);
    expect(state.exhausted()).toBe(false);
  });

  it('appendData marks the list exhausted when the page adds no row', () => {
    const {state, methods} = setup([makeAlert({id: 'a'})], 1);
    methods.appendData([makeAlert({id: 'a'})], 30, 1);
    expect(state.alerts().map(a => a.id)).toEqual(['a']);
    expect(state.exhausted()).toBe(true);
  });

  it('clearData drops the rows of a query that failed to reload', () => {
    const {state, methods} = setup([makeAlert({id: 'a'})], 1, {exhausted: true});
    methods.clearData();
    expect(state.alerts()).toEqual([]);
    expect(state.totalCount()).toBe(0);
    expect(state.exhausted()).toBe(false);
  });
});
