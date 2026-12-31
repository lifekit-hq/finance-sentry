import {provideHttpClient} from '@angular/common/http';
import {provideHttpClientTesting} from '@angular/common/http/testing';
import {type Signal, signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {By} from '@angular/platform-browser';
import {provideRouter, Router} from '@angular/router';
import {provideApiBaseUrl} from '@lifekit-hq/core';
import {
  ASYNC_STATE_SHOW_DELAY_MS,
  CmnDrawerService,
  CmnPullRefreshService,
  PageComponent,
} from '@lifekit-hq/ui';
import {Subject} from 'rxjs';

import {ViewportService} from '../../../../shared/services/viewport.service';
import {CategoryStore} from '../../../../shared/store/categories/categories.store';
import {TransactionLedgerStore} from '../../store/transaction-ledger/transaction-ledger.store';
import {DashboardRangeUtils} from '../../utils/dashboard-range.utils';
import {LedgerPeriodUtils} from '../../utils/ledger-period.utils';
import {TransactionLedgerComponent} from './transaction-ledger.component';

const ROW = {
  transactionId: 't1',
  accountId: 'a1',
  bankName: 'Monzo',
  currency: 'USD',
  amount: -5,
  amountUsd: -5,
  date: '2026-10-06T09:00:00Z',
  postedDate: null,
  description: 'Coffee',
  transactionType: 'debit',
  merchantCategory: null,
  isPending: false,
};

const CATEGORIES = [
  {key: 'INCOME', label: 'Income', sortOrder: 1, changeGroup: 'fixed'},
  {key: 'FOOD_AND_DRINK', label: 'Food and drink', sortOrder: 2, changeGroup: 'daily'},
  {key: 'ENTERTAINMENT', label: 'Entertainment', sortOrder: 3, changeGroup: 'daily'},
  {key: 'TRAVEL', label: 'Travel', sortOrder: 4, changeGroup: 'other'},
];

function setup(
  type: string | null,
  extra: Record<string, string | string[]> = {},
  rows: unknown[] = [],
  wide = false
) {
  const drawerOpen = vi.fn(() => ({
    beforeClose$: new Subject<void>(),
    afterClosed: () => new Subject<void>(),
    close: vi.fn(),
  }));
  const store = {
    accounts: signal([]),
    outflow: signal<{amount: number; currency: string} | null>(null),
    inflow: signal<{amount: number; currency: string} | null>(null),
    merchantSpend: signal<unknown>(null),
    watchMerchantSpend: vi.fn(),
    changeCategory: vi.fn(),
    categorySpend: signal<unknown[] | null>(null),
    notSpendingIds: signal(new Set<string>()),
    errorMessage: signal(''),
    load: vi.fn(),
    retry: vi.fn(),
    lastSyncedAt: signal<number | null>(null),
    revalidating: signal(false),
    isLoading: signal(false),
    isEmpty: signal(true),
    hasActiveFilter: signal(false),
    noAccounts: signal(false),
    hasMore: signal(false),
    isAppendLoading: signal(false),
    hasAppendError: signal(false),
    loadMore: vi.fn(),
    transactions: signal(rows as never[]),
    accountId: signal<string | null>((extra['account'] as string | undefined) ?? null),
    transactionType: signal<string | null>(type),
    categories: signal<string[]>([extra['category'] ?? []].flat()),
    from: signal<string | null>((extra['from'] as string | undefined) ?? null),
    to: signal<string | null>((extra['to'] as string | undefined) ?? null),
    search: signal((extra['q'] as string | undefined) ?? ''),
    applySearch: vi.fn(),
  };
  TestBed.overrideComponent(TransactionLedgerComponent, {
    set: {providers: [{provide: TransactionLedgerStore, useValue: store}]},
  });
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      provideApiBaseUrl('http://localhost/api/v1'),
      {provide: CmnDrawerService, useValue: {open: drawerOpen}},
      {
        provide: ViewportService,
        useValue: {wide: signal(wide), phone: signal(false), listScrollsInside: signal(true)},
      },
      {
        provide: CategoryStore,
        useValue: {
          labelMap: signal({FAMILY_SUPPORT: 'Family Support', FOOD: 'Food'}),
          filterOptions: signal([]),
          categories: signal(CATEGORIES),
        },
      },
    ],
  });
  const router = TestBed.inject(Router);
  const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
  const fixture = TestBed.createComponent(TransactionLedgerComponent);
  fixture.detectChanges();
  const root = fixture.nativeElement as HTMLElement;
  const chip = (id: string) => root.querySelector(`[data-testid="${id}"]`) as HTMLElement;
  return {chip, navigate, root, store, fixture, drawerOpen};
}

type DismissibleChipElement = HTMLElement & {label: string};

function appliedChips(root: HTMLElement): DismissibleChipElement[] {
  return Array.from(root.querySelectorAll<DismissibleChipElement>('lk-dismissible-chip'));
}

function appliedChip(root: HTMLElement, label: string): DismissibleChipElement {
  const found = appliedChips(root).find(c => c.label === label);
  if (!found) {
    throw new Error(`no applied chip "${label}"`);
  }
  return found;
}

function quickChips(root: HTMLElement): HTMLButtonElement[] {
  return Array.from(
    root.querySelectorAll<HTMLButtonElement>('[data-testid="ledger-quick-chips"] cmn-chip button')
  );
}

function selectedQuickChips(root: HTMLElement): string[] {
  return quickChips(root)
    .filter(b => b.getAttribute('aria-pressed') === 'true')
    .map(b => b.textContent?.trim() ?? '');
}

function filtersButton(root: HTMLElement): HTMLButtonElement {
  return root.querySelector('cmn-filter-bar cmn-badge button') as HTMLButtonElement;
}

describe('TransactionLedgerComponent filter sheet', () => {
  it('opens the responsive Filters sheet from the filter bar', () => {
    const {root, drawerOpen} = setup(null);
    filtersButton(root).click();
    expect(drawerOpen).toHaveBeenCalledWith(
      expect.anything(),
      expect.objectContaining({title: 'Filters', mode: 'responsive'})
    );
  });

  it('seeds the sheet with the filters in the store', () => {
    const {fixture} = setup('credit', {from: '2026-06-01', to: '2026-08-31', category: 'FOOD'});
    expect(fixture.componentInstance.activeSelection()).toEqual({
      from: '2026-06-01',
      to: '2026-08-31',
      type: 'credit',
      categories: ['FOOD'],
      accountId: null,
    });
  });

  it('writes the applied Period + Type + Category + Account to the URL and keeps search', () => {
    const {navigate, fixture} = setup(null, {account: 'a1', q: 'x'});
    fixture.componentInstance.applySelection({
      from: '2026-08-01',
      to: '2026-08-12',
      type: 'debit',
      categories: ['FOOD', 'FAMILY_SUPPORT'],
      accountId: null,
    });
    expect(navigate).toHaveBeenCalledWith([], {
      queryParams: {
        from: '2026-08-01',
        to: '2026-08-12',
        type: 'debit',
        category: ['FOOD', 'FAMILY_SUPPORT'],
        account: null,
      },
      queryParamsHandling: 'merge',
    });
  });
});

describe('TransactionLedgerComponent lead', () => {
  function lead(extra: Record<string, string>, currency = 'EUR') {
    const {store, fixture, root} = setup(null, extra);
    store.outflow.set({amount: 1200, currency});
    fixture.detectChanges();
    const text = (id: string) =>
      root.querySelector(`[data-testid="${id}"]`)?.textContent?.replace(/\s+/g, ' ').trim() ?? '';
    return {lead: text('ledger-lead'), figure: text('ledger-summary')};
  }

  it.each([
    ['this-month', 'Spent this month'],
    ['last-month', 'Spent last month'],
    ['3m', 'Spent in the last 3 months'],
  ] as const)('names the %s period above the figure', (period, phrase) => {
    expect(lead({...LedgerPeriodUtils.dates(period)}).lead).toContain(phrase);
  });

  it('says all time without a date filter', () => {
    expect(lead({}).lead).toContain('Spent all time');
  });

  it('says this range for a custom range', () => {
    expect(lead({from: '2020-01-01', to: '2020-01-31'}).lead).toContain('Spent in this range');
  });

  it('names the money that came in under the figure', () => {
    const {store, fixture, root} = setup(null);
    const line = () => root.querySelector('[data-testid="ledger-inflow"]');
    expect(line()?.textContent?.trim()).toBe('');

    store.inflow.set({amount: 2000, currency: 'EUR'});
    fixture.detectChanges();
    expect(line()?.textContent?.replace(/\s+/g, ' ').trim()).toBe('€2,000.00 came in');
  });

  it('shows the amount in the currency the store resolved, not a fixed dollar', () => {
    const {figure} = lead({account: 'acc-1', ...LedgerPeriodUtils.dates('last-month')});
    expect(figure).toBe('€1,200.00');
  });

  // FIS-153: the lead's bar names the three largest categories and folds the rest into one
  // segment, so the segments still add up to the figure above them.
  const SPEND = [
    {category: 'RENT', amount: 900, currency: 'EUR', sharePct: 60},
    {category: 'FOOD', amount: 300, currency: 'EUR', sharePct: 20},
    {category: 'TRAVEL', amount: 150, currency: 'EUR', sharePct: 10},
    {category: 'SHOPPING', amount: 100, currency: 'EUR', sharePct: 6.7},
    {category: 'FAMILY_SUPPORT', amount: 50, currency: 'EUR', sharePct: 3.3},
  ];

  function leadBar(wide: boolean) {
    const {store, fixture, root} = setup(null, {}, [], wide);
    store.outflow.set({amount: 1500, currency: 'EUR'});
    store.categorySpend.set(SPEND);
    fixture.detectChanges();
    return {fixture, root};
  }

  it('splits the figure into the three largest categories and the rest', () => {
    const {fixture} = leadBar(false);
    expect(fixture.componentInstance.categorySegments().map(s => [s.label, s.value])).toEqual([
      ['Rent', 900],
      ['Food', 300],
      ['Travel', 150],
      ['Other categories', 150],
    ]);
  });

  it('shows the bar in the lead below 1280px', () => {
    const {root} = leadBar(false);
    expect(root.querySelector('[data-testid="ledger-lead-categories"]')).not.toBeNull();
  });

  it('leaves the categories to the pane from 1280px, even with a row open', () => {
    const {fixture, root} = leadBar(true);
    expect(root.querySelector('[data-testid="ledger-lead-categories"]')).toBeNull();
    fixture.componentInstance.select(ROW as never);
    fixture.detectChanges();
    expect(root.querySelector('[data-testid="ledger-lead-categories"]')).toBeNull();
  });
});

describe('TransactionLedgerComponent applied filter chips', () => {
  it('shows no chip row without filters', () => {
    const {root} = setup(null);
    expect(appliedChips(root)).toHaveLength(0);
  });

  it('shows a chip per date range and category, dismissible one by one', () => {
    const {root, navigate} = setup('credit', {
      from: '2026-06-01',
      to: '2026-08-31',
      category: ['FAMILY_SUPPORT', 'FOOD'],
    });
    expect(appliedChips(root).map(c => c.label)).toEqual([
      'Dates: 2026-06-01 – 2026-08-31',
      'Category: Family Support',
      'Category: Food',
    ]);

    appliedChip(root, 'Category: Food').dispatchEvent(
      new CustomEvent('lk-dismissible-chip-remove')
    );
    expect(navigate).toHaveBeenLastCalledWith([], {
      queryParams: {
        from: '2026-06-01',
        to: '2026-08-31',
        type: 'credit',
        category: ['FAMILY_SUPPORT'],
        account: null,
      },
      queryParamsHandling: 'merge',
    });

    appliedChip(root, 'Dates: 2026-06-01 – 2026-08-31').dispatchEvent(
      new CustomEvent('lk-dismissible-chip-remove')
    );
    expect(navigate).toHaveBeenLastCalledWith([], {
      queryParams: expect.objectContaining({from: null, to: null}),
      queryParamsHandling: 'merge',
    });
  });

  it('names a period no quick chip shows by its label', () => {
    const {from, to} = LedgerPeriodUtils.dates('3m');
    const {root} = setup(null, {from, to});
    expect(appliedChips(root).map(c => c.label)).toEqual(['Period: 3M']);
  });

  // The quick chips above the list show the period and the direction, so the dismissible chips
  // under the search do not say them a second time.
  it('says a period and a direction once, on the quick chips', () => {
    const {from, to} = LedgerPeriodUtils.dates('last-month');
    const {root} = setup('debit', {from, to});
    expect(appliedChips(root)).toEqual([]);
    expect(selectedQuickChips(root)).toEqual(['Last month', 'Out']);
  });

  it('selects no quick chip for dates no period names, and names them on the Dates chip', () => {
    const {root} = setup(null, {from: '2026-06-01', to: '2026-08-31'});
    expect(selectedQuickChips(root)).toEqual([]);
    expect(appliedChips(root).map(c => c.label)).toEqual(['Dates: 2026-06-01 – 2026-08-31']);
  });

  it('Clear drops every sheet filter, account included, and leaves search alone', () => {
    const {root, navigate} = setup('debit', {account: 'a1', category: 'FOOD', from: '2026-06-01'});
    const clear = Array.from(
      root.querySelectorAll<HTMLButtonElement>('cmn-filter-bar button')
    ).find(b => b.textContent?.trim() === 'Clear');
    clear?.click();
    expect(navigate).toHaveBeenCalledWith([], {
      queryParams: {from: null, to: null, type: null, category: null, account: null},
      queryParamsHandling: 'merge',
    });
  });

  it('counts the filters the quick chips do not show on the filter button badge', () => {
    const {root} = setup('debit', {category: ['FOOD', 'FAMILY_SUPPORT'], from: '2026-06-01'});
    expect(root.querySelector('cmn-badge')?.textContent).toContain('3');
  });
});

// The quick chips are the standard periods, This month and Last month, then the direction.
describe('TransactionLedgerComponent quick chips', () => {
  it('offers This month and Last month, then Out and In', () => {
    const {root} = setup(null);
    expect(quickChips(root).map(b => b.textContent?.trim())).toEqual([
      'This month',
      'Last month',
      'Out',
      'In',
    ]);
    expect(selectedQuickChips(root)).toEqual([]);
  });

  it.each(['this-month', 'last-month'] as const)(
    'narrows the list to %s and shows all time when it is chosen again',
    period => {
      const dates = LedgerPeriodUtils.dates(period);
      const {chip, navigate} = setup(null);
      chip(`ledger-quick-${period}`).querySelector('button')?.click();
      expect(navigate).toHaveBeenLastCalledWith([], {
        queryParams: expect.objectContaining(dates),
        queryParamsHandling: 'merge',
      });

      TestBed.resetTestingModule();
      const chosen = setup(null, {...dates});
      expect(selectedQuickChips(chosen.root)).toEqual([
        period === 'this-month' ? 'This month' : 'Last month',
      ]);
      chosen.chip(`ledger-quick-${period}`).querySelector('button')?.click();
      expect(chosen.navigate).toHaveBeenLastCalledWith([], {
        queryParams: expect.objectContaining({from: null, to: null}),
        queryParamsHandling: 'merge',
      });
    }
  );

  it('narrows the list to one direction and shows both when it is chosen again', () => {
    const {root, navigate} = setup(null);
    quickChips(root)[2].click();
    expect(navigate).toHaveBeenLastCalledWith([], {
      queryParams: expect.objectContaining({type: 'debit'}),
      queryParamsHandling: 'merge',
    });

    TestBed.resetTestingModule();
    const chosen = setup('credit');
    quickChips(chosen.root)[3].click();
    expect(chosen.navigate).toHaveBeenLastCalledWith([], {
      queryParams: expect.objectContaining({type: null}),
      queryParamsHandling: 'merge',
    });
  });
});

describe('TransactionLedgerComponent account filter', () => {
  const TWO_ACCOUNTS = [
    {accountId: 'a1', label: 'Monzo'},
    {accountId: 'a2', label: 'AIB'},
  ] as never;

  it('no longer renders the period or account chip rows on the page', () => {
    const {store, fixture, root} = setup(null);
    store.accounts.set(TWO_ACCOUNTS);
    fixture.detectChanges();
    expect(root.querySelector('[data-testid="period-chips"]')).toBeNull();
    expect(root.querySelector('[data-testid="account-chips"]')).toBeNull();
  });

  it('seeds the sheet with the account in the store', () => {
    const {fixture} = setup(null, {account: 'a1'});
    expect(fixture.componentInstance.activeSelection().accountId).toBe('a1');
  });

  it('shows the account as a removable applied chip and counts it in the badge', () => {
    const {store, fixture, root, navigate} = setup(null, {account: 'a2'});
    store.accounts.set(TWO_ACCOUNTS);
    fixture.detectChanges();
    expect(appliedChips(root).map(c => c.label)).toEqual(['Account: AIB']);
    expect(root.querySelector('cmn-badge')?.textContent).toContain('1');

    appliedChip(root, 'Account: AIB').dispatchEvent(new CustomEvent('lk-dismissible-chip-remove'));
    expect(navigate).toHaveBeenLastCalledWith([], {
      queryParams: expect.objectContaining({account: null}),
      queryParamsHandling: 'merge',
    });
  });

  it('holds the account chip until the account resolves instead of labelling it Unknown', () => {
    const {store, fixture, root} = setup(null, {account: 'a2'});
    expect(appliedChips(root)).toEqual([]);

    store.accounts.set(TWO_ACCOUNTS);
    fixture.detectChanges();
    expect(appliedChips(root).map(c => c.label)).toEqual(['Account: AIB']);
  });

  it('writes the applied account to the URL with the other sheet filters', () => {
    const {navigate, fixture} = setup(null, {q: 'x'});
    fixture.componentInstance.applySelection({
      from: null,
      to: null,
      type: null,
      categories: [],
      accountId: 'a2',
    });
    expect(navigate).toHaveBeenCalledWith([], {
      queryParams: {from: null, to: null, type: null, category: null, account: 'a2'},
      queryParamsHandling: 'merge',
    });
  });
});

describe('TransactionLedgerComponent search box', () => {
  const searchBox = (root: HTMLElement) =>
    root.querySelector('input[type="search"]') as HTMLInputElement;

  it('starts from the search the store holds', async () => {
    const {root, fixture} = setup(null, {q: 'netflix'});
    await fixture.whenStable();
    fixture.detectChanges();
    expect(searchBox(root).value).toBe('netflix');
  });

  it('feeds typed text to the store', () => {
    const {root, store} = setup(null);
    const feed = store.applySearch.mock.calls[0][0] as Signal<string>;

    const input = searchBox(root);
    input.value = 'spotify';
    input.dispatchEvent(new Event('input'));

    expect(feed()).toBe('spotify');
  });

  it('never writes the URL itself', () => {
    const {root, navigate} = setup(null);
    const input = searchBox(root);
    input.value = 'spotify';
    input.dispatchEvent(new Event('input'));
    expect(navigate).not.toHaveBeenCalled();
  });

  it('restores the box when the store search changes (back/forward)', async () => {
    const {root, store, fixture} = setup(null, {q: 'netflix'});
    store.search.set('spotify');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(searchBox(root).value).toBe('spotify');
  });

  it('labels each day as a list section', () => {
    const {store, fixture, root} = setup(null);
    store.transactions.set([ROW] as never);
    store.isEmpty.set(false);
    fixture.detectChanges();
    expect(root.querySelectorAll('cmn-list-section')).toHaveLength(1);
    expect(root.querySelector('cmn-list-section section')?.getAttribute('aria-labelledby')).toBe(
      root.querySelector('cmn-list-section h2 span')?.id
    );
  });
});

describe('TransactionLedgerComponent rows', () => {
  it('opens the detail from the native button of the row', () => {
    const {store, fixture, root} = setup(null);
    store.transactions.set([ROW] as never);
    store.isEmpty.set(false);
    const select = vi.spyOn(fixture.componentInstance, 'select');
    fixture.detectChanges();

    const row = root.querySelector('[data-testid="ledger-row"]');
    const open = row?.querySelector<HTMLButtonElement>('button');
    expect(row?.hasAttribute('role')).toBe(false);
    expect(open?.type).toBe('button');
    expect(open?.textContent).toContain('Coffee');

    open?.click();
    expect(select).toHaveBeenCalledTimes(1);
    expect(fixture.componentInstance.detailOpen()).toBe(true);
  });

  it('moves the selection one row when the page reports an arrow key, and stops at both ends', () => {
    const {store, fixture} = setup(null);
    store.transactions.set([ROW, {...ROW, transactionId: 'tx-2'}] as never);
    store.isEmpty.set(false);
    fixture.detectChanges();
    const page = fixture.componentInstance;
    const arrow = (direction: 1 | -1): void =>
      fixture.debugElement
        .query(By.directive(PageComponent))
        .componentInstance.selectStep.emit(direction);

    arrow(1);
    expect(page.selected()?.transactionId).toBe(ROW.transactionId);
    arrow(-1);
    expect(page.selected()?.transactionId).toBe(ROW.transactionId);
    arrow(1);
    expect(page.selected()?.transactionId).toBe('tx-2');
    arrow(1);
    expect(page.selected()?.transactionId).toBe('tx-2');
    expect(page.detailOpen()).toBe(true);
  });

  // FIS-153: an outgoing row the outflow leaves out (here a move to savings) wears an arrows mark
  // and says Not spending, so the list explains the figure above it.
  function rowsWith(notSpending: string[]) {
    const TRANSFER = {
      ...ROW,
      transactionId: 't2',
      description: 'To Savings',
      amount: -500,
      amountUsd: -500,
      merchantCategory: 'TRANSFER_OUT',
    };
    const {store, fixture, root} = setup(null);
    store.transactions.set([ROW, TRANSFER] as never);
    store.notSpendingIds.set(new Set(notSpending));
    store.isEmpty.set(false);
    fixture.detectChanges();
    const row = (name: string) =>
      Array.from(root.querySelectorAll<HTMLElement>('[data-testid="ledger-row"]')).find(r =>
        r.textContent?.includes(name)
      ) as HTMLElement;
    return {row};
  }

  it('marks an outgoing row the outflow leaves out as Not spending', () => {
    const {row} = rowsWith(['t2']);
    const transfer = row('To Savings');
    expect(transfer.querySelector('[data-testid="ledger-row-not-spending-mark"]')).not.toBeNull();
    expect(transfer.querySelector('cmn-institution-avatar')).toBeNull();
    expect(transfer.querySelector('[data-testid="row-facts"]')?.textContent).toContain(
      'Not spending'
    );
    expect(transfer.textContent).toContain('500.00');
  });

  it('leaves a spending row with its bank mark and no marker', () => {
    const {row} = rowsWith(['t2']);
    const coffee = row('Coffee');
    expect(coffee.querySelector('cmn-institution-avatar')).not.toBeNull();
    expect(coffee.querySelector('[data-testid="ledger-row-not-spending-mark"]')).toBeNull();
    expect(coffee.querySelector('[data-testid="row-facts"]')?.textContent).not.toContain(
      'Not spending'
    );
  });

  it('never marks an incoming row, even one the summary lists', () => {
    const {fixture, store} = setup(null);
    store.notSpendingIds.set(new Set([ROW.transactionId]));
    expect(
      fixture.componentInstance.notSpending({...ROW, transactionType: 'credit', amount: 5} as never)
    ).toBe(false);
  });
});

describe('TransactionLedgerComponent detail', () => {
  const FOOD_ROW = {...ROW, merchantCategory: 'FOOD_AND_DRINK', postedDate: '2026-10-06'};

  function opened(row: object = FOOD_ROW) {
    const {store, fixture} = setup(null, {}, [row]);
    store.isEmpty.set(false);
    fixture.componentInstance.select(row as never);
    fixture.detectChanges();
    const request = store.watchMerchantSpend.mock.calls[0][0] as Signal<unknown>;
    return {store, fixture, request};
  }

  it('asks for the merchant line of the open row, from two months back or its own month', () => {
    const {request, fixture} = opened();
    expect(request()).toEqual({
      transactionId: ROW.transactionId,
      from: LedgerPeriodUtils.merchantSince('2026-10-06'),
    });

    fixture.componentInstance.detailOpen.set(false);
    expect(request()).toBeNull();
  });

  it('hands the detail the merchant line only for the row it was read for', () => {
    const {store, fixture} = opened();
    const spend = {direction: 'out', amount: 42.1, currency: 'EUR', count: 4, from: '2026-08-01'};

    store.merchantSpend.set({transactionId: 'another', spend});
    expect(fixture.componentInstance.merchantSpend()).toBeNull();

    store.merchantSpend.set({transactionId: ROW.transactionId, spend});
    expect(fixture.componentInstance.merchantSpend()).toEqual(spend);
  });

  it('offers the other categories of the row group and hands the choice to the store', () => {
    const {fixture, store} = opened();
    expect(fixture.componentInstance.categoryChoices().map(c => c.key)).toEqual(['ENTERTAINMENT']);

    fixture.componentInstance.changeCategory(FOOD_ROW as never, 'ENTERTAINMENT');
    expect(store.changeCategory).toHaveBeenCalledWith({
      transactionId: ROW.transactionId,
      category: 'ENTERTAINMENT',
    });
  });

  it('reads the open row as the list holds it now, once a change lands', () => {
    const {fixture, store} = opened();
    store.transactions.set([{...FOOD_ROW, merchantCategory: 'ENTERTAINMENT'}] as never);
    expect(fixture.componentInstance.selectedRow()?.merchantCategory).toBe('ENTERTAINMENT');
    expect(fixture.componentInstance.categoryChoices().map(c => c.key)).toEqual(['FOOD_AND_DRINK']);
  });
});

describe('TransactionLedgerComponent pane breakdown link', () => {
  it('carries the ledger window to the breakdown, with at least one closed month of history', () => {
    const {fixture} = setup(null, {from: '2026-10-01', to: '2026-10-31'});
    const params = fixture.componentInstance.breakdownParams() as Record<string, unknown>;

    expect(params['from']).toBe('2026-10-01');
    expect(params['to']).toBe('2026-10-31');
    expect(params['months']).toBeGreaterThanOrEqual(1);
  });

  it('sends the whole history up to today for an open start, as the dashboard link does', () => {
    const {fixture} = setup(null);
    const params = fixture.componentInstance.breakdownParams() as Record<string, unknown>;

    expect(params['from']).toBeUndefined();
    expect(params['to']).toBe(new Date().toISOString().slice(0, 10));
    expect(params['months']).toBe(DashboardRangeUtils.months('all'));
  });

  it('ends an open end today', () => {
    const {fixture} = setup(null, {from: '2026-10-01'});
    const params = fixture.componentInstance.breakdownParams() as Record<string, unknown>;

    expect(params['from']).toBe('2026-10-01');
    expect(params['to']).toBe(new Date().toISOString().slice(0, 10));
  });
});

describe('TransactionLedgerComponent async states', () => {
  it('shows the section skeleton, once the show delay has passed, while loading', async () => {
    const {store, fixture, root} = setup(null);
    store.isEmpty.set(false);
    store.isLoading.set(true);
    fixture.detectChanges();

    // A load under the show delay draws no indicator, so a fast response never flashes one.
    expect(root.querySelector('cmn-skeleton')).toBeNull();
    await new Promise(resolve => setTimeout(resolve, ASYNC_STATE_SHOW_DELAY_MS + 50));
    fixture.detectChanges();

    expect(root.querySelectorAll('cmn-skeleton[shape="section"]').length).toBeGreaterThan(0);
    expect(root.querySelector('[data-testid="ledger-row"]')).toBeNull();
  });

  it('words the empty state differently with and without an active filter', () => {
    const {store, fixture, root} = setup(null);
    fixture.detectChanges();
    expect(root.textContent).toContain('No transactions found');

    store.hasActiveFilter.set(true);
    fixture.detectChanges();
    expect(root.textContent).toContain('Clear filters');
    expect(root.textContent).not.toContain('Connect an account');
  });

  it('asks for an account when none is connected, whatever period the ledger opened on', () => {
    const {store, fixture, root} = setup(null, {...LedgerPeriodUtils.dates('this-month')});
    store.noAccounts.set(true);
    fixture.detectChanges();

    expect(root.textContent).toContain('No transactions found');
    expect(root.textContent).toContain('Connect an account');
    expect(root.textContent).not.toContain('Clear filters');
  });

  it('shows the error with a Retry that reloads the ledger', () => {
    const {store, fixture, root} = setup(null);
    store.errorMessage.set('Failed to load transactions.');
    fixture.detectChanges();

    expect(root.querySelector('cmn-alert')?.textContent).toContain('Failed to load transactions.');
    root.querySelector<HTMLElement>('cmn-alert cmn-button button')?.click();
    expect(store.retry).toHaveBeenCalledOnce();
  });

  it('never renders an error as the empty state', () => {
    const {store, fixture, root} = setup(null);
    store.errorMessage.set('Failed to load transactions.');
    store.isEmpty.set(false);
    fixture.detectChanges();

    expect(root.textContent).not.toContain('No transactions found');
  });

  it('paints the rows a revisit restored at once while they revalidate', () => {
    const {store, fixture, root} = setup(null, {}, [ROW]);
    store.isEmpty.set(false);
    store.revalidating.set(true);
    store.isLoading.set(true);
    fixture.detectChanges();

    expect(root.querySelector('cmn-skeleton')).toBeNull();
    expect(root.querySelectorAll('[data-testid="ledger-row"]')).toHaveLength(1);
    expect(root.querySelector('.animate-cmn-fade-in')).toBeNull();
  });

  it('fades the first rows in where they replace the skeleton', () => {
    const {store, fixture, root} = setup(null);
    store.transactions.set([ROW] as never);
    store.isEmpty.set(false);
    fixture.detectChanges();

    expect(root.querySelector('.animate-cmn-fade-in [data-testid="ledger-row"]')).not.toBeNull();
  });

  it('keeps the loaded rows on screen through a reload', async () => {
    const {store, fixture, root} = setup(null);
    store.transactions.set([ROW] as never);
    store.isEmpty.set(false);
    fixture.detectChanges();
    store.isLoading.set(true);
    fixture.detectChanges();
    await new Promise(resolve => setTimeout(resolve, ASYNC_STATE_SHOW_DELAY_MS + 50));
    fixture.detectChanges();

    expect(root.querySelector('cmn-skeleton')).toBeNull();
    expect(root.querySelectorAll('[data-testid="ledger-row"]')).toHaveLength(1);
  });

  it('shows the last data with a last-synced notice instead of an error while offline', () => {
    vi.spyOn(window.navigator, 'onLine', 'get').mockReturnValue(false);
    const {store, fixture, root} = setup(null);
    store.transactions.set([ROW] as never);
    store.isEmpty.set(false);
    store.lastSyncedAt.set(Date.now());
    store.errorMessage.set('Failed to load transactions.');
    fixture.detectChanges();

    expect(root.querySelector('[data-testid="offline-notice"]')?.textContent).toContain(
      "You're offline"
    );
    expect(root.textContent).not.toContain('Failed to load transactions.');
    expect(root.querySelectorAll('[data-testid="ledger-row"]')).toHaveLength(1);
    vi.restoreAllMocks();
  });
});

function buttonLabelled(root: HTMLElement, label: string): HTMLButtonElement | undefined {
  return Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find(
    b => b.textContent?.trim() === label
  );
}

describe('TransactionLedgerComponent filtered empty state', () => {
  const MONO = {accountId: 'a1', label: 'Monobank 4305'};

  function filtered(extra: Record<string, string | string[]>) {
    const ctx = setup(null, extra);
    ctx.store.accounts.set([MONO] as never);
    ctx.store.hasActiveFilter.set(true);
    ctx.fixture.detectChanges();
    return ctx;
  }

  it('names the account and the quick period', () => {
    const {root} = filtered({account: 'a1', ...LedgerPeriodUtils.dates('this-month')});
    expect(root.textContent).toContain('No transactions on Monobank 4305 for this month');
  });

  it('words the 3M period as the last 3 months', () => {
    const {root} = filtered({...LedgerPeriodUtils.dates('3m')});
    expect(root.textContent).toContain('No transactions for the last 3 months');
  });

  it('names a custom range by its dates', () => {
    const {root} = filtered({from: '2020-01-01', to: '2020-01-31'});
    expect(root.textContent).toContain('No transactions for 2020-01-01 – 2020-01-31');
  });

  it('names a one-sided range without a "for"', () => {
    const from = filtered({from: '2020-01-01'});
    expect(from.root.textContent).toContain('No transactions from 2020-01-01');
    expect(from.root.textContent).not.toContain('for from');
    TestBed.resetTestingModule();
    const until = filtered({to: '2020-01-31'});
    expect(until.root.textContent).toContain('No transactions until 2020-01-31');
    expect(until.root.textContent).not.toContain('for until');
  });

  it('names only the account when no date filter is set', () => {
    const {root} = filtered({account: 'a1'});
    expect(root.textContent).toContain('No transactions on Monobank 4305');
    expect(root.textContent).not.toContain('Monobank 4305 for');
  });

  it('widens a narrower quick period to the last 3 months', () => {
    const {root, navigate} = filtered({...LedgerPeriodUtils.dates('last-month')});
    buttonLabelled(root, 'Show last 3 months')?.click();
    expect(navigate).toHaveBeenCalledWith([], {
      queryParams: LedgerPeriodUtils.dates('3m'),
      queryParamsHandling: 'merge',
    });
  });

  it('offers no widening from 3M or from a custom range', () => {
    const threeMonths = filtered({...LedgerPeriodUtils.dates('3m')});
    expect(buttonLabelled(threeMonths.root, 'Show last 3 months')).toBeUndefined();
    TestBed.resetTestingModule();
    const custom = filtered({from: '2020-01-01', to: '2020-01-31'});
    expect(buttonLabelled(custom.root, 'Show last 3 months')).toBeUndefined();
  });

  it('clears the account, search and every filter from the URL', () => {
    const {root, navigate} = filtered({account: 'a1', q: 'x', ...LedgerPeriodUtils.dates('3m')});
    buttonLabelled(root, 'Clear filters')?.click();
    expect(navigate).toHaveBeenCalledWith([], {
      queryParams: {account: null, q: null, from: null, to: null, type: null, category: null},
      queryParamsHandling: 'merge',
    });
  });
});

describe('TransactionLedgerComponent pull to refresh', () => {
  it('reloads the ledger through the store', async () => {
    const {store, fixture} = setup(null);
    const pullRefresh = TestBed.inject(CmnPullRefreshService);
    fixture.detectChanges();
    store.load.mockClear();

    expect(pullRefresh.available()).toBe(true);
    await pullRefresh.refresh();

    expect(store.load).toHaveBeenCalledTimes(1);
  });
});
