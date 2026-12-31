import {provideHttpClient, withXhr} from '@angular/common/http';
import {provideHttpClientTesting} from '@angular/common/http/testing';
import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';
import {provideApiBaseUrl} from '@lifekit-hq/core';
import {CmnDrawerService, type Nullable} from '@lifekit-hq/ui';
import {describe, expect, it, vi} from 'vitest';

import {ViewportService} from '../../../../shared/services/viewport.service';
import {CategoryStore} from '../../../../shared/store/categories/categories.store';
import {TransactionDrawerComponent} from '../../components/transaction-drawer/transaction-drawer.component';
import {NET_WORTH_BRIDGE_WINDOW} from '../../providers/net-worth-bridge-window.provider';
import {FlowBreakdownStore} from '../../store/flow-breakdown/flow-breakdown.store';
import {FlowBreakdownComponent} from './flow-breakdown.component';

const GROUP = {
  bucket: 'spending',
  label: 'Spending',
  note: 'counted',
  counted: true,
  totalUsd: 100,
  items: [
    {
      transactionId: 't1',
      accountId: 'a1',
      bankName: 'Monobank',
      accountLast4: '1234',
      currency: 'UAH',
      amount: 4100,
      amountUsd: 100,
      date: '2026-09-12',
      description: 'Silpo groceries',
      merchantName: null,
      category: null,
      direction: 'out',
      bucket: 'spending',
      counterpartyName: null,
      flowRole: null,
    },
  ],
};

const drawer = {open: vi.fn()};
const setAccountFilter = vi.fn();

type ChipRowElement = HTMLElement & {options: {value: string; label: string}[]; selected: string[]};

function render(
  group: Omit<typeof GROUP, 'items'> & {items: object[]} = GROUP,
  range: Nullable<{from: Nullable<string>; to: string; months: number}> = null,
  accountFilter: Nullable<string> = null,
  state: {
    isLoading?: boolean;
    isEmpty?: boolean;
    errorMessage?: string;
    accountChips?: {accountId: string; label: string}[];
    phone?: boolean;
  } = {}
) {
  const store = {
    month: signal('2026-09'),
    range: signal(range),
    isLoading: signal(state.isLoading ?? false),
    isEmpty: signal(state.isEmpty ?? false),
    errorMessage: signal(state.errorMessage ?? null),
    accountChips: signal(state.accountChips ?? []),
    setAccountFilter,
    accountFilter: signal(accountFilter),
    groups: signal([group]),
    incomeFormatted: signal('$0'),
    spendingFormatted: signal('$100'),
    investedFormatted: signal('$0'),
    savedFormatted: signal('$0'),
  };
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      // The whole-book cards (bridge, outlook, FIRE) load their own feeds; they stay pending here.
      provideHttpClient(withXhr()),
      provideHttpClientTesting(),
      provideApiBaseUrl('http://localhost/api/v1'),
      {provide: CategoryStore, useValue: {labelMap: signal({})}},
      {provide: CmnDrawerService, useValue: drawer},
      ...(state.phone === undefined
        ? []
        : [
            {
              provide: ViewportService,
              useValue: {phone: signal(state.phone), listScrollsInside: signal(!state.phone)},
            },
          ]),
    ],
  });
  TestBed.overrideComponent(FlowBreakdownComponent, {
    set: {
      providers: [
        {provide: FlowBreakdownStore, useValue: store},
        {
          provide: NET_WORTH_BRIDGE_WINDOW,
          useValue: signal({from: '2026-09-01', to: '2026-10-01'}),
        },
      ],
    },
  });
  const fixture = TestBed.createComponent(FlowBreakdownComponent);
  fixture.detectChanges();
  return fixture.nativeElement as HTMLElement;
}

describe('FlowBreakdownComponent whole book', () => {
  it('draws the bridge, the outlook, FIRE, the cashflow profile and the goals above the account filter', () => {
    const el = render(GROUP, null, null, {
      accountChips: [
        {accountId: 'a', label: 'A'},
        {accountId: 'b', label: 'B'},
      ],
    });
    const book = el.querySelector('[data-testid="breakdown-book"]');
    const filter = el.querySelector('lk-chip-row');

    expect(book?.querySelector('fns-net-worth-bridge')).not.toBeNull();
    expect(
      book?.querySelector('[data-testid="breakdown-outlook"] fns-net-worth-projection')
    ).not.toBeNull();
    expect(
      book?.querySelector('[data-testid="breakdown-outlook"] fns-monthly-income-lens')
    ).not.toBeNull();
    expect(book?.querySelector('fns-fire-tile')).not.toBeNull();
    expect(book?.querySelector('fns-cashflow-profile')).not.toBeNull();
    expect(book?.querySelector('fns-goals-progress')).not.toBeNull();
    expect(book?.querySelector('fns-payday-transfer-tile')).not.toBeNull();
    expect(book?.compareDocumentPosition(filter as Node)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
  });
});

describe('FlowBreakdownComponent phone layout', () => {
  it('renders list rows with description, bank·date subtitle and both amounts below md', () => {
    const rows = render().querySelector('[data-testid="breakdown-rows"]');
    expect(rows?.className).toContain('md:hidden');
    const row = rows?.querySelector('cmn-list-item-row');
    expect(row?.textContent).toContain('Silpo groceries');
    expect(row?.textContent).toContain('Monobank ••1234 · Sep 12');
    expect(row?.textContent).toContain('−');
    expect(row?.textContent).toContain('$100');
  });

  it('keeps the counterparty tag, or the category tag, on phone rows', () => {
    const withCounterparty = {...GROUP.items[0], counterpartyName: 'Alice'};
    const withCategory = {...GROUP.items[0], category: 'groceries'};
    const el = render({...GROUP, items: [withCounterparty, withCategory]});
    const rows = el.querySelectorAll('[data-testid="breakdown-rows"] cmn-list-item-row');
    expect(rows[0].querySelector('cmn-tag')?.textContent).toContain('Alice');
    expect(rows[1].querySelector('cmn-tag')?.textContent?.trim()).toBe('Groceries');
  });

  it('keeps the table for md and up only', () => {
    const table = render().querySelector('table');
    expect(table?.parentElement?.className).toContain('hidden');
    expect(table?.parentElement?.className).toContain('md:block');
  });

  it('uses the 16px phone gutter and two-column stats', () => {
    const el = render();
    expect(el.firstElementChild?.tagName.toLowerCase()).toBe('cmn-page');
    expect(el.querySelector('.grid')?.className).toContain('grid-cols-2');
    expect(el.firstElementChild?.className).not.toContain('overflow-auto');
  });
});

describe('FlowBreakdownComponent window mode', () => {
  it('names the window and drops the month stepper', () => {
    const el = render(GROUP, {from: '2026-10-01', to: '2026-10-17', months: 1});

    expect(el.querySelector('[data-testid="breakdown-window"]')?.textContent).toContain(
      'from Oct 1, 2026 to Oct 17, 2026'
    );
    expect(el.querySelector('cmn-month-stepper')).toBeNull();
  });

  it('words an all-time window as open-ended', () => {
    const el = render(GROUP, {from: null, to: '2026-10-17', months: 120});

    expect(el.querySelector('[data-testid="breakdown-window"]')?.textContent).toContain(
      'up to Oct 17, 2026'
    );
  });

  it('keeps the month stepper in month mode', () => {
    const el = render();

    expect(el.querySelector('cmn-month-stepper')).not.toBeNull();
    expect(el.querySelector('[data-testid="breakdown-window"]')).toBeNull();
  });

  it('describes the month beside the stepper on a wider window', () => {
    const el = render(GROUP, null, null, {phone: false});

    expect(el.textContent).toContain('Every transaction of the month');
  });

  it('starts the row with the stepper on a phone, where the description is left out', () => {
    const el = render(GROUP, null, null, {phone: true});
    const stepper = el.querySelector('cmn-month-stepper');

    expect(el.textContent).not.toContain('Every transaction of the month');
    expect(stepper?.parentElement?.firstElementChild).toBe(stepper);
  });
});

describe('FlowBreakdownComponent drill-downs', () => {
  const href = (el: HTMLElement, testId: string): Nullable<string> =>
    el.querySelector(`[data-testid="${testId}"]`)?.getAttribute('href') ?? null;

  it('links the income and spending cards to the month window of credits and debits', () => {
    const el = render();

    expect(href(el, 'breakdown-income-link')).toBe(
      '/transactions?type=credit&from=2026-09-01&to=2026-09-30'
    );
    expect(href(el, 'breakdown-spending-link')).toBe(
      '/transactions?type=debit&from=2026-09-01&to=2026-09-30'
    );
  });

  it('carries a dashboard window into the card links, open-ended for all time', () => {
    const windowed = render(GROUP, {from: '2026-10-01', to: '2026-10-17', months: 1});
    expect(href(windowed, 'breakdown-spending-link')).toBe(
      '/transactions?type=debit&from=2026-10-01&to=2026-10-17'
    );

    TestBed.resetTestingModule();
    const allTime = render(GROUP, {from: null, to: '2026-10-17', months: 120});
    expect(href(allTime, 'breakdown-income-link')).toBe('/transactions?type=credit&to=2026-10-17');
  });

  it('carries a selected account chip into the card links and omits it otherwise', () => {
    const chipped = render(GROUP, null, 'a1');
    expect(href(chipped, 'breakdown-income-link')).toBe(
      '/transactions?type=credit&account=a1&from=2026-09-01&to=2026-09-30'
    );
    expect(href(chipped, 'breakdown-spending-link')).toBe(
      '/transactions?type=debit&account=a1&from=2026-09-01&to=2026-09-30'
    );

    TestBed.resetTestingModule();
    expect(href(render(), 'breakdown-income-link')).toBe(
      '/transactions?type=credit&from=2026-09-01&to=2026-09-30'
    );
  });

  it('links the account text to the ledger for that account and window', () => {
    expect(href(render(), 'breakdown-account-link')).toBe(
      '/transactions?account=a1&from=2026-09-01&to=2026-09-30'
    );
  });

  it('links the category tag to the ledger for that category and window', () => {
    const el = render({...GROUP, items: [{...GROUP.items[0], category: 'groceries'}]});

    expect(href(el, 'breakdown-category-link')).toBe(
      '/transactions?category=groceries&from=2026-09-01&to=2026-09-30'
    );
  });

  it('links the counterparty tag to the ledger searched by that name when the row spells it', () => {
    const el = render({
      ...GROUP,
      items: [{...GROUP.items[0], counterpartyName: 'Anna K', description: 'Від: Anna K'}],
    });

    expect(href(el, 'breakdown-counterparty-link')).toBe(
      '/transactions?q=Anna%20K&from=2026-09-01&to=2026-09-30'
    );
  });

  it('leaves the counterparty tag unlinked when the ledger search could not find the name', () => {
    const el = render({...GROUP, items: [{...GROUP.items[0], counterpartyName: 'Landlord'}]});

    expect(el.querySelector('[data-testid="breakdown-counterparty-link"]')).toBeNull();
    expect(el.textContent).toContain('Landlord');
  });

  it('opens the transaction drawer from the row button without following the account link', () => {
    drawer.open.mockClear();
    const el = render();

    el.querySelector<HTMLElement>('[data-testid="breakdown-account-link"]')?.click();
    expect(drawer.open).not.toHaveBeenCalled();

    el.querySelector<HTMLElement>('tr[data-testid="breakdown-row"] button')?.click();
    expect(drawer.open).toHaveBeenCalledWith(
      TransactionDrawerComponent,
      expect.objectContaining({
        data: expect.objectContaining({transactionId: 't1', transactionType: 'debit'}),
      })
    );
  });

  it('keeps table rows as native rows with a native button and links that stay outside it', () => {
    const el = render({...GROUP, items: [{...GROUP.items[0], category: 'groceries'}]});
    const row = el.querySelector('tr[data-testid="breakdown-row"]');
    const open = row?.querySelector('button[data-testid="breakdown-row-open"]');

    expect(row?.hasAttribute('role')).toBe(false);
    expect(row?.hasAttribute('tabindex')).toBe(false);
    expect(open?.getAttribute('type')).toBe('button');
    for (const testId of ['breakdown-account-link', 'breakdown-category-link']) {
      const link = row?.querySelector(`a[data-testid="${testId}"]`);
      expect(link).not.toBeNull();
      expect(open?.contains(link ?? null)).toBe(false);
    }
  });

  it('opens the transaction drawer from the mobile row button', () => {
    drawer.open.mockClear();
    const el = render();
    const row = el.querySelector('div[data-testid="breakdown-row"]');

    expect(row?.hasAttribute('role')).toBe(false);
    row
      ?.querySelector<HTMLElement>('cmn-list-item-row[data-testid="breakdown-row-open"] button')
      ?.click();
    expect(drawer.open).toHaveBeenCalledTimes(1);
  });
});

describe('FlowBreakdownComponent async states', () => {
  const noRange = null;
  const noFilter = null;

  it('shows skeleton rows and no groups while loading', () => {
    const el = render(GROUP, noRange, noFilter, {isLoading: true});

    expect(el.querySelectorAll('cmn-skeleton').length).toBeGreaterThan(0);
    expect(el.querySelector('[data-testid="breakdown-row"]')).toBeNull();
  });

  it('words the empty state for the month, or for a dashboard window', () => {
    const month = render(GROUP, noRange, noFilter, {isEmpty: true});
    expect(month.textContent).toContain('No transactions in this month');

    TestBed.resetTestingModule();
    const window = render(GROUP, {from: '2026-08-01', to: '2026-09-30', months: 2}, noFilter, {
      isEmpty: true,
    });
    expect(window.textContent).toContain('No transactions in this window');
  });

  it('keeps the groups under a persistent error banner', () => {
    const el = render(GROUP, noRange, noFilter, {errorMessage: 'Failed to load.'});

    expect(el.querySelector('cmn-alert')?.textContent).toContain('Failed to load.');
    expect(el.querySelector('[data-testid="breakdown-row"]')).not.toBeNull();
  });

  it('shows the groups with no banner when loaded', () => {
    const el = render();

    expect(el.querySelector('cmn-alert')).toBeNull();
    expect(el.querySelector('[data-testid="breakdown-row"]')).not.toBeNull();
  });
});

describe('FlowBreakdownComponent account chips', () => {
  const CHIPS = [
    {accountId: 'a1', label: 'Monobank · 1234'},
    {accountId: 'a2', label: 'Revolut · 9876'},
  ];
  const row = (el: HTMLElement) =>
    el.querySelector('[data-testid="breakdown-account-chips"]') as Nullable<ChipRowElement>;

  beforeEach(() => setAccountFilter.mockReset());

  it('hides the row for a single account', () => {
    expect(row(render(GROUP, null, null, {accountChips: [CHIPS[0]]}))).toBeNull();
  });

  it('offers All accounts first and lights the filtered account', () => {
    const chips = row(render(GROUP, null, 'a2', {accountChips: CHIPS}));

    expect(chips?.options.map(o => o.label)).toEqual([
      'All accounts',
      'Monobank · 1234',
      'Revolut · 9876',
    ]);
    expect(chips?.selected).toEqual(['a2']);
  });

  it('lights All accounts when no account is filtered', () => {
    expect(row(render(GROUP, null, null, {accountChips: CHIPS}))?.selected).toEqual(['all']);
  });

  it('filters by the pressed account and clears the filter from All accounts', () => {
    const chips = row(render(GROUP, null, 'a1', {accountChips: CHIPS}));
    const press = (value: string) =>
      chips?.dispatchEvent(
        new CustomEvent('lk-chip-row-change', {detail: {selected: [value], value}})
      );

    press('a2');
    press('all');

    expect(setAccountFilter.mock.calls).toEqual([['a2'], [null]]);
  });
});
