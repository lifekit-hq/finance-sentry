import {
  ApplicationRef,
  computed,
  getDebugNode,
  type Signal,
  signal,
  type TemplateRef,
} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';
import {type AsyncStatus} from '@lifekit-hq/core';
import {
  ASYNC_STATE_SHOW_DELAY_MS,
  CmnDrawerService,
  type FilterBarSheetContext,
  type Nullable,
  ToastService,
} from '@lifekit-hq/ui';
import {type Alert, type AlertFilter} from '@shared/models/alert/alert.model';
import {Subject} from 'rxjs';
import {describe, expect, it, vi} from 'vitest';

import {ViewportService} from '../../../../shared/services/viewport.service';
import {type AlertFilterSheetComponent} from '../../components/alert-filter-sheet/alert-filter-sheet.component';
import {AlertsStore} from '../../store/alerts/alerts.store';
import {AlertsComponent} from './alerts.component';

const UNREAD_COUNT = 3;
const TOTAL_COUNT = 45;

const toast = {show: vi.fn()};
const drawerOpen = vi.fn(() => ({
  beforeClose$: new Subject<void>(),
  afterClosed: () => new Subject<void>(),
  close: vi.fn(),
}));

type DismissibleChipElement = HTMLElement & {label: string};

function render(
  filter: AlertFilter = 'all',
  unreadCount = 0,
  alerts: Alert[] = [],
  async: {status?: AsyncStatus; errorMessage?: Nullable<string>; search?: string} = {},
  phone = false
) {
  // As in the store: the load status is the one state, and isLoading reads it.
  const status = signal<AsyncStatus>(async.status ?? (async.errorMessage ? 'error' : 'success'));
  const store = {
    alerts: signal(alerts),
    filter: signal(filter),
    search: signal(async.search ?? ''),
    unreadCount: signal(unreadCount),
    totalCount: signal(TOTAL_COUNT),
    hasMore: signal(true),
    isAppendLoading: signal(false),
    hasAppendError: signal(false),
    loadMore: vi.fn(),
    setFilter: vi.fn(),
    applySearch: vi.fn(),
    status,
    isLoading: computed(() => status() === 'loading'),
    errorMessage: signal<Nullable<string>>(async.errorMessage ?? null),
    query: signal({filter, search: ''}),
    load: vi.fn(),
    markRead: vi.fn(),
    markAllRead: vi.fn(),
    dismiss: vi.fn(),
    undoDismiss: vi.fn(() => true),
    flushDismissals: vi.fn(),
  };
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      {provide: AlertsStore, useValue: store},
      {provide: CmnDrawerService, useValue: {open: drawerOpen}},
      {provide: ToastService, useValue: toast},
      {
        provide: ViewportService,
        useValue: {phone: signal(phone), listScrollsInside: signal(!phone)},
      },
    ],
  });
  const fixture = TestBed.createComponent(AlertsComponent);
  fixture.detectChanges();
  const el = fixture.nativeElement as HTMLElement;
  return {fixture, el, store, component: fixture.componentInstance};
}

function appliedChips(root: HTMLElement): DismissibleChipElement[] {
  return Array.from(root.querySelectorAll<DismissibleChipElement>('lk-dismissible-chip'));
}

function filtersButton(root: HTMLElement): HTMLButtonElement {
  return root.querySelector('cmn-filter-bar cmn-badge button') as HTMLButtonElement;
}

function clearButton(root: HTMLElement): HTMLButtonElement | undefined {
  return Array.from(root.querySelectorAll<HTMLButtonElement>('cmn-filter-bar button')).find(
    b => b.textContent?.trim() === 'Clear'
  );
}

/** Renders the sheet template the filter bar hands the drawer and returns the sheet in it. */
function openSheet(root: HTMLElement, close: () => void): AlertFilterSheetComponent {
  filtersButton(root).click();
  const [, config] = drawerOpen.mock.calls.at(-1) as unknown as [
    unknown,
    {data: {template: TemplateRef<FilterBarSheetContext>}},
  ];
  const view = config.data.template.createEmbeddedView({
    $implicit: drawerOpen.mock.results.at(-1)?.value,
    close,
  });
  TestBed.inject(ApplicationRef).attachView(view);
  view.detectChanges();
  const host = view.rootNodes.find((n: Node) => n instanceof HTMLElement) as HTMLElement;
  return getDebugNode(host)?.componentInstance as AlertFilterSheetComponent;
}

describe('AlertsComponent filter flow', () => {
  beforeEach(() => drawerOpen.mockClear());

  it('shows no applied filter and no badge count for the unfiltered list', () => {
    const {el, component} = render('all', UNREAD_COUNT);

    expect(component.activeFilterCount()).toBe(0);
    expect(appliedChips(el)).toHaveLength(0);
    expect(clearButton(el)).toBeUndefined();
  });

  it('counts the filter and shows it as a removable chip with Clear', () => {
    const {el, component} = render('warning');

    expect(component.activeFilterCount()).toBe(1);
    expect(appliedChips(el).map(c => c.label)).toEqual(['Warnings']);
    expect(clearButton(el)).toBeDefined();
  });

  it('opens the responsive Filters sheet from the filter bar', () => {
    const {el} = render('error');

    filtersButton(el).click();

    expect(drawerOpen).toHaveBeenCalledWith(
      expect.anything(),
      expect.objectContaining({title: 'Filters', mode: 'responsive'})
    );
  });

  it('seeds the sheet with the current filter, applies the chosen one and closes', () => {
    const close = vi.fn();
    const {el, store} = render('error');

    const sheet = openSheet(el, close);
    expect(sheet.initial()).toBe('error');
    sheet.applied.emit('unread');

    expect(store.setFilter).toHaveBeenCalledWith('unread');
    expect(close).toHaveBeenCalled();
  });

  it('clears the filter from the chip and from Clear', () => {
    const {el, store} = render('info');

    clearButton(el)?.click();
    appliedChips(el)[0].dispatchEvent(new CustomEvent('lk-dismissible-chip-remove'));

    expect(store.setFilter).toHaveBeenCalledTimes(2);
    expect(store.setFilter).toHaveBeenCalledWith('all');
  });

  it('feeds typed search text to the store', () => {
    const {el, store} = render();
    const feed = store.applySearch.mock.calls[0][0] as Signal<string>;

    const input = el.querySelector('input[type="search"]') as HTMLInputElement;
    input.value = 'rent';
    input.dispatchEvent(new Event('input'));

    expect(feed()).toBe('rent');
  });

  it('starts the search box from the search the store holds', async () => {
    const {el, fixture} = render('all', 0, [], {search: 'rent'});
    await fixture.whenStable();
    fixture.detectChanges();

    expect((el.querySelector('input[type="search"]') as HTMLInputElement).value).toBe('rent');
  });

  it('pages the list through lk-infinite-list instead of a pager', () => {
    const {el, store} = render('all', 0, [
      {
        id: 'a1',
        title: 'T',
        message: 'M',
        severity: 'Info',
        type: 'SyncFailed',
        isRead: true,
        isResolved: false,
        createdAt: '2026-09-22T10:00:00Z',
      } as unknown as Alert,
    ]);
    const list = el.querySelector('[data-testid="alerts-list"]') as HTMLElement & {
      hasMore: boolean;
    };

    expect(el.querySelector('[data-testid="alerts-pager"]')).toBeNull();
    expect(list.hasMore).toBe(true);
    list.dispatchEvent(new CustomEvent('lk-infinite-list-load-more', {bubbles: true}));
    list.dispatchEvent(new CustomEvent('lk-infinite-list-retry', {bubbles: true}));

    expect(store.loadMore).toHaveBeenCalledTimes(2);
  });
});

describe('AlertsComponent async states', () => {
  const ALERT = {
    id: 'a1',
    title: 'Budget exceeded',
    message: 'You went over',
    severity: 'Warning',
    type: 'BudgetExceeded',
    isRead: false,
    isResolved: false,
    createdAt: '2026-09-22T10:00:00Z',
  } as unknown as Alert;

  function retryButton(host: HTMLElement) {
    return Array.from(host.querySelectorAll('button')).find(b => b.textContent?.trim() === 'Retry');
  }

  it('shows the section skeleton, not the empty copy, once a slow load outlasts the delay', async () => {
    const {el, fixture} = render('all', 0, [], {status: 'loading'});
    await new Promise(resolve => setTimeout(resolve, ASYNC_STATE_SHOW_DELAY_MS + 50));
    fixture.detectChanges();

    expect(
      el.querySelector('[data-testid="alerts-skeleton"] cmn-skeleton[shape="section"]')
    ).not.toBeNull();
    expect(el.textContent).not.toContain('All your accounts are healthy.');
  });

  it('shows the load error and reloads the current query on Retry', () => {
    const {el, store, fixture} = render('warning', 0, [], {errorMessage: 'Failed to load alerts.'});

    expect(el.textContent).toContain('Failed to load alerts.');
    expect(el.textContent).not.toContain('Try a different filter.');

    retryButton(el)?.click();
    fixture.detectChanges();

    expect(store.load).toHaveBeenCalledWith({filter: 'warning', search: ''});
  });

  it('replaces the previous query rows with the error when the new query fails', () => {
    const {el} = render('error', 1, [ALERT], {errorMessage: 'Failed to load alerts.'});

    expect(el.textContent).toContain('Failed to load alerts.');
    expect(el.querySelector('[data-testid="alert-row"]')).toBeNull();
  });

  it('shows the filter-aware empty state when no alert matches', () => {
    const {el} = render('error');

    expect(el.textContent).toContain('No error alerts');
    expect(el.textContent).toContain('Try a different filter.');
  });

  it('shows the search-aware empty state when the search matches nothing', () => {
    const {el} = render('error', 0, [], {search: 'rent'});

    expect(el.textContent).toContain('No matching alerts');
    expect(el.textContent).toContain('Try a different search or filter.');
  });

  it('shows the all-clear copy when there are no alerts at all', () => {
    const {el} = render('all');

    expect(el.textContent).toContain('No alerts');
    expect(el.textContent).toContain('All your accounts are healthy.');
  });

  it('offers Show all alerts on a narrowed empty list and resets the filter and search', () => {
    const {el, store, component, fixture} = render('error', 0, [], {search: 'rent'});
    const showAll = () =>
      Array.from(el.querySelectorAll('button')).find(
        b => b.textContent?.trim() === 'Show all alerts'
      );

    showAll()?.click();
    fixture.detectChanges();

    expect(store.setFilter).toHaveBeenCalledWith('all');
    expect(component.query()).toBe('');
  });

  it('offers no Show all alerts when the inbox is simply empty', () => {
    const {el} = render('all');

    expect(
      Array.from(el.querySelectorAll('button')).find(
        b => b.textContent?.trim() === 'Show all alerts'
      )
    ).toBeUndefined();
  });

  // FIS-208: an empty inbox is a plain list on a PC. The list column is narrower beside the pane,
  // so a search that reloads the list keeps the layout until its page lands.
  it('keeps the pane through the first load, until it knows the inbox is empty', () => {
    const {store, component} = render('all', 0, [], {status: 'idle'});
    expect(component.kind()).toBe('split');

    store.status.set('loading');
    expect(component.kind()).toBe('split');

    store.status.set('success');
    expect(component.kind()).toBe('list');
  });

  it('keeps the plain list while a search reloads it, until the page with rows lands', () => {
    const {store, component} = render('all', 0, [], {search: 'rent'});
    expect(component.kind()).toBe('list');

    store.status.set('loading');
    expect(component.kind()).toBe('list');

    store.alerts.set([ALERT]);
    store.status.set('success');
    expect(component.kind()).toBe('split');
  });

  it('lists the alerts once loaded', () => {
    const {el} = render('all', 1, [ALERT]);

    expect(el.querySelectorAll('[data-testid="alert-row"]').length).toBe(1);
    expect(el.querySelector('[data-testid="alerts-skeleton"]')).toBeNull();
  });

  it('paints the rows a revisit finds at once, without replaying the fade-in', () => {
    const {el} = render('all', 1, [ALERT]);

    expect(el.querySelector('[data-testid="alert-row"]')).not.toBeNull();
    expect(el.querySelector('.animate-cmn-fade-in')).toBeNull();
  });

  it('fades the first rows in where they replace the skeleton', () => {
    const {el, store, fixture} = render('all', 0, [], {status: 'loading'});
    store.alerts.set([ALERT]);
    store.status.set('success');
    fixture.detectChanges();

    expect(el.querySelector('.animate-cmn-fade-in [data-testid="alert-row"]')).not.toBeNull();
  });

  it('groups open Error and Warning alerts under Needs you and the rest under For your information', () => {
    const info = {
      ...ALERT,
      id: 'a0',
      title: 'AAPL reports earnings soon',
      severity: 'Info' as const,
    };
    const resolved = {
      ...ALERT,
      id: 'a2',
      title: 'Old sync error',
      severity: 'Error' as const,
      isResolved: true,
    };
    const {el} = render('all', 1, [ALERT, info, resolved]);
    const sections = Array.from(el.querySelectorAll('cmn-list-section section'));

    expect(sections.map(s => s.querySelector('h2')?.textContent?.trim())).toEqual([
      'Needs you',
      'For your information',
    ]);
    expect(
      sections.map(s =>
        Array.from(s.querySelectorAll('[data-testid="alert-title"]')).map(t =>
          t.textContent?.trim()
        )
      )
    ).toEqual([['Budget exceeded'], ['AAPL reports earnings soon', 'Old sync error']]);
  });

  it('draws no heading for a group with no rows', () => {
    const {el} = render('all', 0, [{...ALERT, severity: 'Info' as const}]);

    expect(
      Array.from(el.querySelectorAll('cmn-list-section h2')).map(h => h.textContent?.trim())
    ).toEqual(['For your information']);
  });

  it('says how many unread alerts need the owner, the same figure as the badge', () => {
    const {el} = render('all', 3, [ALERT]);

    expect(el.querySelector('[data-testid="alerts-subtitle"]')?.textContent?.trim()).toBe(
      '3 unread alerts need you'
    );
  });

  it('says it in the singular for one', () => {
    const {el} = render('all', 1, [ALERT]);

    expect(el.querySelector('[data-testid="alerts-subtitle"]')?.textContent?.trim()).toBe(
      '1 unread alert needs you'
    );
  });

  it('says nothing new needs the owner when the badge count is zero', () => {
    const {el} = render('all', 0, [ALERT]);

    expect(el.querySelector('[data-testid="alerts-subtitle"]')?.textContent?.trim()).toBe(
      'Nothing new needs you'
    );
  });

  it('leaves the line out on a phone, where the tab badge carries the count', () => {
    const {el} = render('all', 3, [ALERT], {}, true);

    expect(el.querySelector('[data-testid="alerts-subtitle"]')).toBeNull();
    expect(el.querySelector('cmn-page')?.hasAttribute('data-cmn-fill')).toBe(false);
  });

  it('lets a long title wrap instead of cutting it off', () => {
    const long = 'Your Revolut connection stopped syncing three days ago and needs a new consent';
    const {el} = render('all', 1, [{...ALERT, title: long}]);
    const title = el.querySelector('[data-testid="alert-title"]') as HTMLElement;

    expect(title.textContent?.trim()).toBe(long);
    expect(title.className).not.toContain('truncate');
  });

  it('says Resolved on the row of a resolved alert, so it does not read as open', () => {
    const {el} = render('all', 0, [{...ALERT, isResolved: true}]);

    expect(el.querySelector('[data-testid="alert-resolved"]')?.textContent?.trim()).toBe(
      'Resolved'
    );
  });

  it('does not say Resolved on an open alert', () => {
    const {el} = render('all', 1, [ALERT]);

    expect(el.querySelector('[data-testid="alert-resolved"]')).toBeNull();
  });
});

describe('AlertsComponent detail and dismissing', () => {
  const ALERT = {
    id: 'a1',
    title: 'Budget exceeded',
    message: 'You went over',
    severity: 'Warning' as const,
    type: 'BudgetBreach',
    isRead: false,
    isResolved: false,
    createdAt: '2026-09-22T10:00:00Z',
  } as unknown as Alert;

  beforeEach(() => toast.show.mockClear());

  it('opens the alert in the detail and marks it read', () => {
    const {store, component, fixture} = render('all', 1, [ALERT]);

    component.select(ALERT);
    fixture.detectChanges();

    expect(component.detailOpen()).toBe(true);
    expect(component.selected()?.id).toBe('a1');
    expect(store.markRead).toHaveBeenCalledWith('a1');
  });

  it('does not mark an alert read again when it is already read', () => {
    const {store, component} = render('all', 0, [{...ALERT, isRead: true}]);

    component.select({...ALERT, isRead: true});

    expect(store.markRead).not.toHaveBeenCalled();
  });

  it('dismisses with a toast that offers Undo, and Undo brings the alert back', () => {
    const {store, component} = render('all', 1, [ALERT]);
    store.dismiss.mockReturnValue(true);

    component.dismiss(ALERT);

    expect(store.dismiss).toHaveBeenCalledWith(ALERT);
    const [message, variant, options] = toast.show.mock.calls.at(-1) as [
      string,
      string,
      {action: {label: string; run: () => void}},
    ];
    expect([message, variant, options.action.label]).toEqual(['Alert dismissed', 'info', 'Undo']);
    options.action.run();
    expect(store.undoDismiss).toHaveBeenCalledWith('a1');
  });

  it('says so when Undo comes after the dismissal reached the server', () => {
    const {store, component} = render('all', 1, [ALERT]);
    store.dismiss.mockReturnValue(true);
    store.undoDismiss.mockReturnValue(false);

    component.dismiss(ALERT);
    (toast.show.mock.calls.at(-1)?.[2] as {action: {run: () => void}}).action.run();

    expect(toast.show).toHaveBeenLastCalledWith(
      "Can't undo: that alert was already dismissed",
      'warning'
    );
  });

  it('offers no Undo for an alert the store already sent to the server', () => {
    const {store, component} = render('all', 0, [ALERT]);
    store.dismiss.mockReturnValue(false);

    component.dismiss(ALERT);

    expect(toast.show).toHaveBeenLastCalledWith('Alert dismissed', 'info', undefined);
  });

  it('closes the detail of the alert it dismisses', () => {
    const {component} = render('all', 1, [ALERT]);
    component.select(ALERT);

    component.dismiss(ALERT);

    expect(component.detailOpen()).toBe(false);
  });

  it('marks all read even when only an informational alert is unread', () => {
    const {store, component} = render('all', 0, [{...ALERT, severity: 'Info' as const}]);

    component.markAllRead();

    expect(store.markAllRead).toHaveBeenCalledOnce();
  });

  it('marks all read when the badge counts unread alerts on pages not loaded yet', () => {
    const {store, component} = render('all', 4, [{...ALERT, isRead: true}]);

    component.markAllRead();

    expect(store.markAllRead).toHaveBeenCalledOnce();
  });

  it('moves the selection one row through both groups and reads the row it lands on', () => {
    const info = {...ALERT, id: 'a2', severity: 'Info' as const};
    const {store, component} = render('all', 1, [ALERT, info]);
    component.select(ALERT);
    store.markRead.mockClear();

    component.step(1);

    expect(component.selected()?.id).toBe('a2');
    expect(store.markRead).toHaveBeenCalledWith('a2');
    component.step(1);
    expect(component.selected()?.id).toBe('a2');
    component.step(-1);
    expect(component.selected()?.id).toBe('a1');
  });

  it('does nothing for Mark all read when every listed alert is read', () => {
    const {store, component} = render('all', 0, [{...ALERT, isRead: true}]);

    component.markAllRead();

    expect(store.markAllRead).not.toHaveBeenCalled();
  });

  it('tells the server about open dismissals when the app is hidden, not before', () => {
    const {store} = render('all', 1, [ALERT]);
    const state = vi.spyOn(document, 'visibilityState', 'get');

    state.mockReturnValue('visible');
    document.dispatchEvent(new Event('visibilitychange'));
    expect(store.flushDismissals).not.toHaveBeenCalled();

    state.mockReturnValue('hidden');
    document.dispatchEvent(new Event('visibilitychange'));
    expect(store.flushDismissals).toHaveBeenCalledOnce();
    state.mockRestore();
  });

  it('tells the server about open dismissals when the page closes', () => {
    const {store, fixture} = render('all', 1, [ALERT]);

    fixture.destroy();

    expect(store.flushDismissals).toHaveBeenCalledOnce();
  });
});
