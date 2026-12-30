import {TestBed} from '@angular/core/testing';
import {ActivatedRoute, Router} from '@angular/router';
import {ASYNC_STATE_SHOW_DELAY_MS, CmnDialogService, CmnDrawerService} from '@lifekit-hq/ui';
import {of} from 'rxjs';
import {onTestFinished} from 'vitest';

import {type Headline} from '../../../../shared/models/headline/headline.model';
import {
  type AccountBalanceItem,
  type Institution,
  type NetWorthBreakdownRow,
} from '../../../../shared/models/wealth/wealth.model';
import {type ClosedAccountRow} from '../../models/account-lifecycle/account-lifecycle.model';
import {AccountsStore} from '../../store/accounts/accounts.store';
import {ConnectStore} from '../../store/connect/connect.store';
import {baseInstitution, setup, setupFixture} from './accounts-list.component.fixtures';

/** The first disclosure row's toggle under `root`: label and sublabel live on it, `aria-expanded` is its state. */
const toggleIn = (root: ParentNode | null | undefined): HTMLButtonElement | null =>
  root?.querySelector<HTMLButtonElement>('cmn-disclosure-row button[aria-controls]') ?? null;
const isOpen = (root: ParentNode | null | undefined): boolean =>
  toggleIn(root)?.getAttribute('aria-expanded') === 'true';
/** The first institution row's facts, in reading order; the warning line is read on its own. */
const factsOf = (root: HTMLElement): string[] =>
  Array.from(
    root.querySelectorAll(
      '[data-testid="institution-row"] [data-testid="row-facts"] > span:not([data-testid="row-warning"])'
    )
  ).map(fact => fact.textContent?.trim() ?? '');
const rowButton = (root: HTMLElement, index: number): HTMLButtonElement | null =>
  root.querySelectorAll('[data-testid="institution-row"]')[index]?.querySelector('button') ?? null;

describe('AccountsListComponent growth sections', () => {
  it('draws one performance card under the brokerage section', () => {
    const el = setup({provider: 'ibkr', category: 'brokerage'});
    const growth = el.querySelector('[data-testid="brokerage-section-growth"]');

    expect(growth?.querySelector('fns-brokerage-growth')).not.toBeNull();
    expect(growth?.querySelector('fns-growth-of-ten-thousand')).toBeNull();
    expect(el.querySelector('[data-testid="crypto-section-growth"]')).toBeNull();
  });

  it('draws the crypto sleeve growth under the crypto section', () => {
    const growth = setup({category: 'crypto'}).querySelector(
      '[data-testid="crypto-section-growth"] fns-brokerage-growth'
    );

    expect(growth?.getAttribute('sleeve')).toBe('crypto');
  });

  it.each([
    ['brokerage', 'ibkr', 'Performance'],
    ['crypto', 'binance', 'Crypto performance'],
  ] as const)(
    'keeps the %s performance panel closed until it is opened',
    (category, provider, label) => {
      const row = setup({provider, category}).querySelector(
        `[data-testid="${category}-section-growth"]`
      );
      const toggle = row?.querySelector<HTMLButtonElement>('button[aria-controls]');

      expect(toggle?.textContent).toContain(label);
      expect(toggle?.getAttribute('aria-expanded')).toBe('false');
    }
  );

  it('opens the performance panel when this device left it open', () => {
    const fixture = setupFixture({provider: 'ibkr', category: 'brokerage'}, [], {
      open: {'growth:brokerage': true},
    });
    const toggle = (fixture.nativeElement as HTMLElement)
      .querySelector('[data-testid="brokerage-section-growth"]')
      ?.querySelector<HTMLButtonElement>('button[aria-controls]');

    expect(toggle?.getAttribute('aria-expanded')).toBe('true');
  });

  it('draws no growth under the banks', () => {
    expect(
      setup({category: 'banking'}).querySelector('[data-testid$="-section-growth"]')
    ).toBeNull();
  });
});

describe('AccountsListComponent sync status', () => {
  const dot = (element: HTMLElement): HTMLElement | null =>
    element.querySelector('[data-testid="avatar-status"]');

  it.each([
    ['pending', 'bg-status-warning', 'Not synced yet'],
    ['dormant', 'bg-text-disabled', 'Dormant'],
  ] as const)(
    'says a %s institution in words and marks it on the avatar',
    (syncStatus, colour, note) => {
      const element = setup({syncStatus});

      expect(factsOf(element)).toEqual(['0 accounts', note]);
      expect(dot(element)?.className).toContain(colour);
    }
  );

  it.each([
    ['retrying', 'Retrying just now'],
    ['stale', 'Stale just now'],
  ] as const)('says how long ago a %s institution last synced', (syncStatus, note) => {
    const element = setup({syncStatus, lastSyncTimestamp: new Date().toISOString()});

    expect(factsOf(element)).toEqual(['0 accounts', note]);
    expect(dot(element)?.className).toContain('bg-status-warning');
  });

  it('says when a healthy institution last synced, beside a green dot that names it', () => {
    const element = setup({syncStatus: 'synced', lastSyncTimestamp: new Date().toISOString()});

    expect(factsOf(element)).toEqual(['0 accounts', 'Synced just now']);
    expect(dot(element)?.className).toContain('bg-status-success');
    expect(dot(element)?.getAttribute('aria-label')).toBe('Last synced just now');
  });

  it('adds no text while a sync is in progress, and says so on the dot', () => {
    const element = setup({
      syncStatus: 'syncing',
      lastSyncTimestamp: new Date().toISOString(),
    });

    expect(factsOf(element)).toEqual(['0 accounts']);
    expect(dot(element)?.getAttribute('aria-label')).toBe('Syncing…');
  });

  it('puts the status on the avatar, not beside the figure', () => {
    const element = setup({syncStatus: 'synced', lastSyncTimestamp: new Date().toISOString()});

    expect(element.querySelector('[data-testid="institution-health-label"]')).toBeNull();
    expect(dot(element)?.closest('cmn-institution-avatar')).not.toBeNull();
  });
});

// FIS-153: a stopped connection says so once on its row, as a warning line; the detail says why.
describe('AccountsListComponent stopped connection row', () => {
  const THREE_DAYS_MS = 3 * 24 * 60 * 60 * 1000;
  const stopped = (syncStatus: 'failed' | 'reauth_required' | 'reconnect_needed') =>
    setup({
      name: 'AIB',
      syncStatus,
      lastSuccessfulSyncTimestamp: new Date(Date.now() - THREE_DAYS_MS).toISOString(),
    });

  it.each([
    ['failed', 'Sync failed'],
    ['reauth_required', 'Reconnect needed'],
    ['reconnect_needed', 'Reconnect needed'],
  ] as const)(
    'warns when a %s connection stopped, and names it on the dot',
    (syncStatus, label) => {
      const element = stopped(syncStatus);
      const dot = element.querySelector('[data-testid="avatar-status"]');

      expect(element.querySelector('[data-testid="row-warning"]')?.textContent?.trim()).toBe(
        'Stopped 3d ago'
      );
      expect(factsOf(element)).toEqual(['0 accounts']);
      expect(dot?.className).toContain('bg-status-error');
      expect(dot?.getAttribute('aria-label')).toBe(label);
    }
  );

  it('leaves the fix to the detail: the row holds no second control', () => {
    const row = stopped('reauth_required').querySelector('[data-testid="institution-row"]');

    expect(row?.querySelectorAll('button')).toHaveLength(1);
    expect(row?.querySelector('cmn-button, cmn-menu')).toBeNull();
  });

  it.each(['synced', 'retrying', 'dormant'] as const)(
    'puts no warning on a %s connection',
    syncStatus => {
      expect(setup({syncStatus}).querySelector('[data-testid="row-warning"]')).toBeNull();
    }
  );
});

describe('AccountsListComponent net worth breakdown', () => {
  const row = (label: string, value: number, percent: number | null): NetWorthBreakdownRow => ({
    label,
    color: '#000',
    value,
    institutionCount: 1,
    percent,
  });

  it('shows a negative category as a plain negative amount', () => {
    const fixture = setupFixture({}, [], {
      hasData: true,
      totalNetWorth: 9185.73,
      breakdown: [row('Brokerage', 9278.96, 100), row('Banking', -93.23, null)],
    });
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';

    expect(text).toContain('-$93.23');
  });
});

describe('AccountsListComponent net worth quality', () => {
  const headline = (overrides: Partial<Headline>): Headline => ({
    amount: 1000,
    percent: null,
    method: 'VALUE',
    scope: 'umbrella',
    window: {to: '2026-10-15'},
    quality: 'COMPLETE',
    reasons: [],
    currency: 'USD',
    ...overrides,
  });
  const header = (state: Parameters<typeof setupFixture>[2]): HTMLElement =>
    setupFixture({}, [], {hasData: true, ...state}).nativeElement as HTMLElement;

  it('shows no badge for a complete total', () => {
    const el = header({totalNetWorth: 1000, headline: headline({})});
    expect(el.querySelector('[data-testid="headline-badge"]')).toBeNull();
  });

  it('badges a stale total', () => {
    const el = header({
      totalNetWorth: 1000,
      headline: headline({
        quality: 'DEGRADED',
        reasons: [{code: 'STALE_SOURCE', source: 'banking'}],
      }),
    });
    expect(el.querySelector('[data-testid="headline-badge"]')?.textContent?.trim()).toBe('Stale');
  });

  it('reads N/A with its badge, and keeps the card, when the total is withheld', () => {
    const el = header({
      totalNetWorth: 0,
      headline: headline({
        amount: null,
        quality: 'UNAVAILABLE',
        reasons: [{code: 'NOT_MEASURABLE'}],
      }),
    });
    expect(el.querySelector('[data-testid="accounts-net-worth"]')?.textContent?.trim()).toBe('N/A');
    expect(el.querySelector('[data-badge="unavailable"]')).not.toBeNull();
  });
});

describe('AccountsListComponent brokerage row', () => {
  it('says what it holds as facts, with its total, like a bank', () => {
    const holding = (accountId: string, accountType: string): AccountBalanceItem => ({
      accountId,
      bankName: 'Interactive Brokers',
      accountType,
      accountNumberLast4: '0000',
      currency: 'USD',
      symbol: accountType === 'cash' ? null : accountId,
      provider: 'ibkr',
      category: 'brokerage',
      currentBalance: 1,
      balanceInBaseCurrency: 400,
      syncStatus: 'synced',
      lastSyncTimestamp: null,
    });
    const element = setup({
      provider: 'ibkr',
      category: 'brokerage',
      syncStatus: 'synced',
      lastSyncTimestamp: new Date().toISOString(),
      totalInBaseCurrency: 800,
      accounts: [
        holding('GOOGL', 'brokerage'),
        holding('BRK.B', 'brokerage'),
        holding('USD', 'cash'),
      ],
    });

    expect(factsOf(element)).toEqual(['2 positions', '$400.00 cash', 'Synced just now']);
    expect(element.querySelector('[data-testid="institution-total"]')?.textContent?.trim()).toBe(
      '$800.00'
    );
  });
});

describe('AccountsListComponent sticky sections and remembered disclosure', () => {
  it('renders each category as a list section with its subtotal in the header', () => {
    const element = setup({syncStatus: 'synced'});

    const heading = element.querySelector('cmn-list-section h2');
    expect(heading?.textContent).toContain('Banks');
    expect(heading?.querySelector('[data-testid="section-subtotal"]')).not.toBeNull();
  });
});

// FIS-153: a row opens its institution in the detail, the pane from 1280px and the sheet below it.
describe('AccountsListComponent institution detail', () => {
  const second: Institution = {...baseInstitution, institutionId: 'inst-2', name: 'Second Bank'};

  it('opens the institution from its row, in the sheet below 1280px', () => {
    const fixture = setupFixture({syncStatus: 'synced'});
    const drawer = TestBed.inject(CmnDrawerService) as unknown as {open: ReturnType<typeof vi.fn>};

    rowButton(fixture.nativeElement as HTMLElement, 0)?.click();
    fixture.detectChanges();

    expect(fixture.componentInstance.detailOpen()).toBe(true);
    expect(fixture.componentInstance.selected()?.institution.name).toBe('Test Bank');
    expect(drawer.open).toHaveBeenCalledWith(
      expect.anything(),
      expect.objectContaining({title: 'Account'})
    );
  });

  it('steps through the rows with the arrow keys and stops at the last', () => {
    const fixture = setupFixture({syncStatus: 'synced'}, [], {more: [second]});
    const cmp = fixture.componentInstance;

    rowButton(fixture.nativeElement as HTMLElement, 0)?.click();
    cmp.step(1);
    expect(cmp.selected()?.institution.name).toBe('Second Bank');
    cmp.step(1);
    expect(cmp.selected()?.institution.name).toBe('Second Bank');
    cmp.step(-1);
    expect(cmp.selected()?.institution.name).toBe('Test Bank');
  });
});

describe('AccountsListComponent subtotals', () => {
  it('shows the section subtotal instead of an institution count', () => {
    const element = setup({syncStatus: 'synced'});

    expect(element.querySelector('[data-testid="section-subtotal"]')?.textContent).toContain(
      '$100.00'
    );
    expect(element.textContent).not.toContain('1 bank');
  });
});

describe('AccountsListComponent reconnect and disconnect', () => {
  function setupActions(provider: string) {
    const connectStore = {openModal: vi.fn(), selectPickedProvider: vi.fn()};
    const dialog = {open: vi.fn().mockReturnValue({afterClosed: () => of(true)})};
    const fixture = setupFixture({provider, syncStatus: 'reauth_required'}, [
      {provide: ConnectStore, useValue: connectStore},
      {provide: CmnDialogService, useValue: dialog},
    ]);
    const store = TestBed.inject(AccountsStore) as unknown as Record<
      string,
      ReturnType<typeof vi.fn>
    >;
    store['disconnectInzhur'] = vi.fn();
    return {cmp: fixture.componentInstance, connectStore, dialog, store};
  }

  it.each([
    ['truelayer', 'Reconnect bank'],
    ['inzhur', 'Reconnect Inzhur'],
  ])('reconnect() opens the %s sign-in as "%s"', (provider, title) => {
    const {cmp, connectStore, dialog} = setupActions(provider);

    expect(cmp.canReconnect({...baseInstitution, provider})).toBe(true);
    cmp.reconnect({provider});

    expect(connectStore.selectPickedProvider).toHaveBeenCalledWith(provider);
    expect(dialog.open).toHaveBeenCalledWith(expect.anything(), expect.objectContaining({title}));
  });

  it('offers no reconnect for a provider that re-authorises outside the connect flow', () => {
    const {cmp, dialog} = setupActions('ibkr');

    expect(cmp.canReconnect({...baseInstitution, provider: 'ibkr'})).toBe(false);
    cmp.reconnect({provider: 'ibkr'});

    expect(dialog.open).not.toHaveBeenCalled();
  });

  it('disconnecting the Inzhur row disconnects Inzhur only', () => {
    const {cmp, store} = setupActions('inzhur');

    cmp.disconnectInstitution({...baseInstitution, provider: 'inzhur', name: 'Inzhur'});

    expect(store['disconnectInzhur']).toHaveBeenCalled();
  });
});

describe('AccountsListComponent async states', () => {
  const render = (state: Parameters<typeof setupFixture>[2]): HTMLElement =>
    setupFixture({}, [], state).nativeElement as HTMLElement;

  it('shows skeleton rows and no institutions while loading', () => {
    vi.useFakeTimers();
    onTestFinished(() => {
      vi.useRealTimers();
    });
    const fixture = setupFixture({}, [], {isLoading: true});
    vi.advanceTimersByTime(ASYNC_STATE_SHOW_DELAY_MS);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;

    expect(el.querySelectorAll('cmn-skeleton').length).toBeGreaterThan(0);
    expect(el.querySelector('[data-testid="account-row"]')).toBeNull();
  });

  it('offers to connect the first account when none exist', () => {
    const el = render({isEmpty: true});

    expect(el.textContent).toContain('No accounts connected yet.');
    expect(el.textContent).toContain('Connect Your First Account');
  });

  it('shows the error with a Retry that reloads the accounts', () => {
    const load = vi.fn();
    const el = render({errorMessage: 'Failed to load accounts.', load});

    expect(el.querySelector('cmn-alert')?.textContent).toContain('Failed to load accounts.');
    const retry = Array.from(el.querySelectorAll<HTMLElement>('cmn-alert cmn-button')).find(b =>
      b.textContent?.includes('Retry')
    );
    retry?.querySelector('button')?.click();
    expect(load).toHaveBeenCalledOnce();
  });

  it('never renders an error as the empty state', () => {
    const el = render({errorMessage: 'Failed to load accounts.', isEmpty: false});

    expect(el.textContent).not.toContain('No accounts connected yet.');
  });

  it('keeps the loaded accounts on screen while a retry loads', () => {
    const el = render({isLoading: true, hasData: true});

    expect(el.querySelector('[data-testid="institution-row"]')).not.toBeNull();
  });

  it('shows the last data with a last-synced notice instead of an error while offline', () => {
    vi.spyOn(window.navigator, 'onLine', 'get').mockReturnValue(false);
    const el = render({errorMessage: 'Failed to load accounts.', hasData: true});

    expect(el.querySelector('[data-testid="offline-notice"]')?.textContent).toContain(
      "You're offline"
    );
    expect(el.textContent).not.toContain('Failed to load accounts.');
    expect(el.querySelector('[data-testid="institution-row"]')).not.toBeNull();
    vi.restoreAllMocks();
  });

  it('shows the institutions with no banner when loaded', () => {
    const el = render({});

    expect(el.querySelector('cmn-alert')).toBeNull();
    expect(el.textContent).not.toContain('No accounts connected yet.');
  });
});

describe('AccountsListComponent reconnect deep link', () => {
  function openWithReconnect(provider: string) {
    const connectStore = {openModal: vi.fn(), selectPickedProvider: vi.fn()};
    const dialog = {open: vi.fn().mockReturnValue({afterClosed: () => of(true)})};
    const navigate = vi.fn().mockResolvedValue(true);
    const fixture = setupFixture({provider, syncStatus: 'reconnect_needed'}, [
      {provide: ConnectStore, useValue: connectStore},
      {provide: CmnDialogService, useValue: dialog},
      {provide: Router, useValue: {navigate}},
      {
        provide: ActivatedRoute,
        useValue: {snapshot: {queryParamMap: new Map([['reconnect', provider]])}},
      },
    ]);
    return {connectStore, dialog, navigate, fixture};
  }

  it("opens the provider's existing reconnect flow from ?reconnect=", () => {
    const {connectStore, dialog} = openWithReconnect('truelayer');

    expect(connectStore.selectPickedProvider).toHaveBeenCalledWith('truelayer');
    expect(dialog.open).toHaveBeenCalledWith(
      expect.anything(),
      expect.objectContaining({title: 'Reconnect bank'})
    );
  });

  it("opens the provider's detail, with no new sign-in, when it has no reconnect flow", () => {
    const {dialog, fixture} = openWithReconnect('ibkr');

    expect(dialog.open).not.toHaveBeenCalled();
    expect(fixture.componentInstance.selected()?.institution.provider).toBe('ibkr');
    expect(fixture.componentInstance.detailOpen()).toBe(true);
  });

  it('drops the parameter so a refresh does not reopen the flow', () => {
    const {navigate} = openWithReconnect('truelayer');

    expect(navigate).toHaveBeenCalledWith(
      [],
      expect.objectContaining({
        queryParams: expect.objectContaining({reconnect: null}),
        replaceUrl: true,
      })
    );
  });
});

describe('AccountsListComponent closed accounts', () => {
  const closedRow: ClosedAccountRow = {
    accountId: 'closed-1',
    bankName: 'Monobank',
    kindLabel: 'Black · UAH',
    last4: '9312',
    closedLabel: 'Closed Mon 12 Oct 2026',
    reasonLabel: 'No longer listed by Monobank',
    lastBalance: 1250.5,
    currency: 'UAH',
    reopenable: true,
  };
  const section = (element: HTMLElement): HTMLElement | null =>
    element.querySelector('[data-testid="closed-accounts"]');

  function setupClosed(state: Parameters<typeof setupFixture>[2] = {}) {
    const dialog = {open: vi.fn().mockReturnValue({afterClosed: () => of(true)})};
    const fixture = setupFixture(
      {syncStatus: 'synced'},
      [{provide: CmnDialogService, useValue: dialog}],
      {
        closed: [closedRow],
        ...state,
      }
    );
    const store = TestBed.inject(AccountsStore) as unknown as Record<
      string,
      ReturnType<typeof vi.fn>
    >;
    return {fixture, element: fixture.nativeElement as HTMLElement, dialog, store};
  }

  it('shows nothing when no account is closed', () => {
    expect(section(setup({syncStatus: 'synced'}))).toBeNull();
  });

  it('counts the closed accounts and starts collapsed', () => {
    const {element} = setupClosed();

    expect(toggleIn(section(element))?.textContent).toContain('Closed accounts (1)');
    expect(isOpen(section(element))).toBe(false);
  });

  it('opens when this device left it open, and records the toggle', () => {
    const setInstitutionOpen = vi.fn();
    const {element} = setupClosed({open: {'closed:accounts': true}, setInstitutionOpen});

    expect(isOpen(section(element))).toBe(true);

    toggleIn(section(element))?.click();
    expect(setInstitutionOpen).toHaveBeenCalledWith('closed:accounts', false);
  });

  it('words a row: bank, card type, currency, last four, closed date, reason and last known balance', () => {
    const {element} = setupClosed();
    const row = element.querySelector('[data-testid="closed-account-row"]') ?? element;

    expect(row.textContent).toContain('Monobank · Black · UAH');
    expect(row.textContent).toContain('•••• 9312');
    expect(row.textContent).toContain('Closed Mon 12 Oct 2026');
    expect(row.querySelector('[data-testid="closed-reason"]')?.textContent).toContain(
      'No longer listed by Monobank'
    );
    expect(row.textContent).toContain('Last known');
    expect(row.querySelector('[data-testid="closed-last-balance"]')?.textContent).toContain(
      '1,250.50'
    );
  });

  it('opens the account history from the row, apart from its menu', () => {
    const {element} = setupClosed();
    const link = element.querySelector('[data-testid="closed-account-row"] > a');

    expect(link?.getAttribute('href')).toBe('/transactions?account=closed-1');
    expect(link?.querySelector('cmn-menu')).toBeNull();
  });

  it('offers Reopen and Remove on a delisted row, only Remove on a replaced card', () => {
    const {fixture} = setupClosed();
    const labels = (row: ClosedAccountRow) =>
      fixture.componentInstance.closedAccountMenu(row).map(item => item.label);

    expect(labels(closedRow)).toEqual(['Connection details', 'Reopen', 'Remove']);
    expect(labels({...closedRow, reopenable: false})).toEqual(['Connection details', 'Remove']);
  });

  it('reopens straight away, without asking', () => {
    const {fixture, store, dialog} = setupClosed();

    fixture.componentInstance.onClosedAccountAction(closedRow, 'reopen');

    expect(store['reopenAccount']).toHaveBeenCalledWith('closed-1');
    expect(dialog.open).not.toHaveBeenCalled();
  });

  it('removes only after the owner confirms', () => {
    const {fixture, store, dialog} = setupClosed();

    fixture.componentInstance.onClosedAccountAction(closedRow, 'remove');

    expect(dialog.open).toHaveBeenCalledWith(
      expect.anything(),
      expect.objectContaining({data: {accountLabel: 'Monobank •••• 9312'}})
    );
    expect(store['disconnectAccount']).toHaveBeenCalledWith('closed-1');
  });

  it('keeps the account when the owner cancels the removal', () => {
    const dialog = {open: vi.fn().mockReturnValue({afterClosed: () => of(false)})};
    const fixture = setupFixture(
      {syncStatus: 'synced'},
      [{provide: CmnDialogService, useValue: dialog}],
      {
        closed: [closedRow],
      }
    );
    const store = TestBed.inject(AccountsStore) as unknown as Record<
      string,
      ReturnType<typeof vi.fn>
    >;

    fixture.componentInstance.onClosedAccountAction(closedRow, 'remove');

    expect(store['disconnectAccount']).not.toHaveBeenCalled();
  });
});

describe('AccountsListComponent ?provider= deep link', () => {
  const route = (provider: string) => ({
    provide: ActivatedRoute,
    useValue: {snapshot: {queryParamMap: new Map([['provider', provider]])}},
  });

  it("opens that provider's detail and scrolls its row into view", () => {
    const scroll = vi.fn();
    Element.prototype.scrollIntoView = scroll;

    const fixture = setupFixture({provider: 'ibkr', category: 'brokerage'}, [route('ibkr')]);
    fixture.detectChanges();

    expect(fixture.componentInstance.selected()?.institution.provider).toBe('ibkr');
    expect(fixture.componentInstance.detailOpen()).toBe(true);
    expect(scroll).toHaveBeenCalledTimes(1);
  });

  it('scrolls nothing when no provider is named', () => {
    const scroll = vi.fn();
    Element.prototype.scrollIntoView = scroll;

    setupFixture({provider: 'ibkr', category: 'brokerage'});

    expect(scroll).not.toHaveBeenCalled();
  });
});
