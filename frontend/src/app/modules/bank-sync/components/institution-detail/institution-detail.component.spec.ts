import {signal} from '@angular/core';
import {type ComponentFixture, TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';

import {
  type AccountBalanceItem,
  type Institution,
} from '../../../../shared/models/wealth/wealth.model';
import {type PositionRow} from '../../../holdings/store/holdings.computed';
import {HoldingsStore} from '../../../holdings/store/holdings.store';
import {type AccountNote} from '../../models/account-lifecycle/account-lifecycle.model';
import {type SyncStreakAccount} from '../../models/sync-streak/sync-streak.model';
import {AccountsStore} from '../../store/accounts/accounts.store';
import {SyncStreaksStore} from '../../store/sync-streaks/sync-streaks.store';
import {InstitutionDetailComponent} from './institution-detail.component';

const THREE_DAYS_MS = 3 * 24 * 60 * 60 * 1000;

const bank: Institution = {
  institutionId: 'inst-1',
  provider: 'truelayer',
  name: 'Test Bank',
  category: 'banking',
  totalInBaseCurrency: 100,
  syncStatus: 'synced',
  lastSyncTimestamp: null,
  lastSuccessfulSyncTimestamp: null,
  accounts: [],
};

interface DetailState {
  positions?: Record<string, PositionRow[]>;
  baseCurrency?: string;
  open?: Record<string, boolean>;
  setInstitutionOpen?: (key: string, isOpen: boolean) => void;
  notes?: Record<string, AccountNote>;
  streaks?: SyncStreakAccount[];
}

function render(
  overrides: Partial<Institution> = {},
  state: DetailState = {}
): {fixture: ComponentFixture<InstitutionDetailComponent>; element: HTMLElement} {
  const institution: Institution = {...bank, ...overrides};
  const store = {
    baseCurrency: signal(state.baseCurrency ?? 'USD'),
    institutionOpen: signal(state.open ?? {}),
    setInstitutionOpen: state.setInstitutionOpen ?? vi.fn(),
    accountNotes: signal(state.notes ?? {}),
    categorySections: signal([
      {category: institution.category, summary: {institutions: [institution]}},
    ]),
  };
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      {provide: AccountsStore, useValue: store},
      {provide: HoldingsStore, useValue: {positionsByProvider: signal(state.positions ?? {})}},
      {provide: SyncStreaksStore, useValue: {streaks: signal(state.streaks ?? [])}},
    ],
  });
  const fixture = TestBed.createComponent(InstitutionDetailComponent);
  fixture.componentRef.setInput('institution', institution);
  fixture.componentRef.setInput('category', institution.category);
  fixture.componentRef.setInput(
    'rowNoun',
    institution.category === 'banking' ? 'account' : 'position'
  );
  fixture.detectChanges();
  return {fixture, element: fixture.nativeElement as HTMLElement};
}

const text = (element: ParentNode, id: string): string =>
  element.querySelector(`[data-testid="${id}"]`)?.textContent?.replace(/\s+/g, ' ').trim() ?? '';
const toggleIn = (root: ParentNode | null | undefined): HTMLButtonElement | null =>
  root?.querySelector<HTMLButtonElement>('cmn-disclosure-row button[aria-controls]') ?? null;
const isOpen = (root: ParentNode | null | undefined): boolean =>
  toggleIn(root)?.getAttribute('aria-expanded') === 'true';

function account(
  accountId: string,
  overrides: Partial<AccountBalanceItem> = {}
): AccountBalanceItem {
  return {
    accountId,
    bankName: 'Test Bank',
    accountType: 'current',
    accountNumberLast4: '1234',
    currency: 'EUR',
    provider: 'truelayer',
    category: 'banking',
    currentBalance: 10,
    balanceInBaseCurrency: 10,
    syncStatus: 'synced',
    lastSyncTimestamp: null,
    ...overrides,
  };
}

// FIS-153: the concept's Accounts detail says a stopped connection's problem once, with its one fix.
describe('InstitutionDetailComponent problem', () => {
  const stoppedSince = (): string => new Date(Date.now() - THREE_DAYS_MS).toISOString();

  it.each(['reauth_required', 'reconnect_needed'] as const)(
    'says a %s connection stopped, when, why, and offers Reconnect',
    syncStatus => {
      const {element, fixture} = render({
        name: 'AIB',
        syncStatus,
        lastSuccessfulSyncTimestamp: stoppedSince(),
      });
      const reconnect = vi.fn();
      fixture.componentInstance.reconnect.subscribe(reconnect);

      const problem = element.querySelector('[data-testid="institution-problem"]');
      expect(problem?.textContent).toContain('AIB stopped syncing');
      expect(problem?.textContent).toContain(
        'Stopped 3d ago. Its balances stay as they were until you sign in again.'
      );
      element
        .querySelector<HTMLButtonElement>('[data-testid="institution-reconnect"] button')
        ?.click();
      expect(reconnect).toHaveBeenCalledWith(expect.objectContaining({provider: 'truelayer'}));
    }
  );

  it('says a failed sync stopped with no Reconnect, since signing in does not fix it', () => {
    const {element} = render({syncStatus: 'failed', lastSuccessfulSyncTimestamp: stoppedSince()});

    expect(text(element, 'institution-problem')).toContain(
      'Stopped 3d ago. Its balances stay as they were while the sync keeps failing.'
    );
    expect(element.querySelector('[data-testid="institution-reconnect"]')).toBeNull();
  });

  it('offers no Reconnect for a provider that re-authorises outside the connect flow', () => {
    const {element} = render({provider: 'ibkr', syncStatus: 'reauth_required'});

    expect(element.querySelector('[data-testid="institution-problem"]')).not.toBeNull();
    expect(element.querySelector('[data-testid="institution-reconnect"]')).toBeNull();
  });

  it('shows the problem in place of the sync line, so it is said once', () => {
    const {element} = render({syncStatus: 'reauth_required'});

    expect(element.querySelector('[data-testid="institution-sync"]')).toBeNull();
    expect(element.textContent).not.toContain('Reconnect needed');
  });

  it('shows no problem for a healthy connection, and says when it last synced', () => {
    const {element} = render({lastSyncTimestamp: new Date().toISOString()});

    expect(element.querySelector('[data-testid="institution-problem"]')).toBeNull();
    expect(text(element, 'institution-sync')).toBe('Last synced just now');
  });
});

// FIS-153: the concept's Accounts detail carries the unattended days, read from the sync streaks.
describe('InstitutionDetailComponent unattended days', () => {
  const streak = (overrides: Partial<SyncStreakAccount>): SyncStreakAccount => ({
    provider: 'truelayer',
    kind: 'BankAccount',
    id: 'acc-1',
    currentDays: 23,
    longestDays: 40,
    lastResetReason: null,
    lastResetOn: null,
    trackedSince: '2026-11-01',
    awaitingReconsent: false,
    meetsTarget: false,
    ...overrides,
  });

  it("counts the bank's unattended days through its accounts", () => {
    const {element} = render({accounts: [account('acc-1')]}, {streaks: [streak({})]});

    expect(text(element, 'institution-unattended')).toBe('23 days in a row');
  });

  it('says the count is held while consent waits to be renewed', () => {
    const {element} = render(
      {accounts: [account('acc-1')]},
      {streaks: [streak({awaitingReconsent: true})]}
    );

    expect(text(element, 'institution-unattended')).toBe('Held until you renew consent');
  });

  it('leaves the line out when the streaks have nothing for it', () => {
    const {element} = render({accounts: [account('acc-1')]}, {streaks: []});

    expect(element.querySelector('[data-testid="institution-unattended"]')).toBeNull();
  });
});

describe('InstitutionDetailComponent header', () => {
  it('names the institution, what it holds and its total', () => {
    const {element} = render({accounts: [account('acc-1'), account('acc-2')]});

    expect(text(element, 'institution-detail-name')).toBe('Test Bank');
    expect(text(element, 'institution-detail-facts')).toBe('2 accounts');
    expect(text(element, 'institution-detail-total')).toBe('$100.00');
  });

  it.each([
    ['truelayer', ['Connection details', 'Reconnect', 'Disconnect']],
    ['ibkr', ['Connection details', 'Disconnect']],
  ])('the %s menu offers %j', (provider, labels) => {
    const {fixture} = render({provider});

    expect(fixture.componentInstance.menu().map(item => item.label)).toEqual(labels);
  });
});

describe('InstitutionDetailComponent account row', () => {
  it('opens the transactions page with that account preselected', () => {
    const {element} = render({accounts: [account('acc-1')]});

    expect(element.querySelector('a[data-testid="account-row"]')?.getAttribute('href')).toBe(
      '/transactions?account=acc-1'
    );
  });

  it('labels a Dormant account quietly in its row', () => {
    const {element} = render({
      provider: 'monobank',
      accounts: [account('acc-eaid', {provider: 'monobank', syncStatus: 'dormant'})],
    });

    expect(text(element, 'account-dormant-label')).toContain('Dormant');
  });
});

describe('InstitutionDetailComponent positions in a brokerage or exchange', () => {
  const holding = (
    accountId: string,
    symbol: string,
    accountType: string,
    overrides: Partial<AccountBalanceItem> = {}
  ): AccountBalanceItem =>
    account(accountId, {
      bankName: 'Interactive Brokers',
      accountType,
      accountNumberLast4: symbol.slice(0, 4),
      currency: symbol,
      symbol: accountType === 'cash' ? null : symbol,
      provider: 'ibkr',
      category: 'brokerage',
      currentBalance: 40,
      balanceInBaseCurrency: 400,
      ...overrides,
    });

  const brokerage = (state: DetailState = {}): HTMLElement =>
    render(
      {
        provider: 'ibkr',
        name: 'Interactive Brokers',
        institutionId: 'ibkr-1',
        category: 'brokerage',
        totalInBaseCurrency: 800,
        accounts: [
          holding('a1', 'GOOGL', 'brokerage', {currentBalance: 40, balanceInBaseCurrency: 6800.5}),
          holding('a2', 'BRK.B', 'brokerage', {currentBalance: 1}),
          holding('a3', 'USD', 'cash', {currentBalance: 400}),
        ],
      },
      state
    ).element;

  it('lists value-first position rows: ticker, size, then value', () => {
    const rows = brokerage().querySelectorAll('[data-testid="position-row"]');

    expect(rows).toHaveLength(2);
    expect(rows[0]?.querySelector('[data-testid="position-ticker"]')?.textContent).toBe('GOOGL');
    expect(rows[0]?.querySelector('[data-testid="position-quantity"]')?.textContent).toBe(
      '40 shares'
    );
    expect(rows[0]?.querySelector('[data-testid="position-value"]')?.textContent).toBe('$6,800.50');
  });

  it('keeps the cash line as a labelled Cash row, not a position', () => {
    const element = brokerage();

    expect(element.querySelector('[data-testid="cash-label"]')?.textContent).toBe('Cash');
    expect(element.querySelectorAll('[data-testid="cash-row"]')).toHaveLength(1);
  });

  it('opens the asset dossier from a position row', () => {
    expect(brokerage().querySelector('a[data-testid="position-row"]')?.getAttribute('href')).toBe(
      '/assets/GOOGL'
    );
  });

  it('ends the list with no link out: the detail is the inventory', () => {
    expect(brokerage().querySelector('[data-testid="institution-investments-link"]')).toBeNull();
  });

  it('gives a bank account list no position rows', () => {
    const {element} = render({accounts: [account('acc-1')]});

    expect(element.querySelector('[data-testid="position-row"]')).toBeNull();
  });

  describe('from the holdings feed', () => {
    const row = (overrides: Partial<PositionRow>): PositionRow => ({
      symbol: 'MSFT',
      provider: 'ibkr',
      providerLabel: 'Interactive Brokers',
      assetClass: 'equity',
      quantity: 3,
      currentPrice: 400,
      averagePrice: 355.56,
      currentValue: 1200,
      pnlPercent: 12.5,
      pnlUsd: 133.33,
      dayChangePct: -1.25,
      dayChangeUsd: -15,
      hiddenReason: null,
      verdict: null,
      verdictGap: null,
      verdictNote: null,
      weightPercent: 50,
      ...overrides,
    });
    const withFeed = (positions: PositionRow[]): HTMLElement =>
      brokerage({positions: {ibkr: positions}});

    it('shows P&L and the day change on a position row', () => {
      const rows = withFeed([row({})]).querySelectorAll('[data-testid="position-row"]');

      expect(rows).toHaveLength(1);
      expect(rows[0]?.querySelector('[data-testid="position-ticker"]')?.textContent).toBe('MSFT');
      expect(rows[0]?.querySelector('[data-testid="position-value"]')?.textContent).toBe(
        '$1,200.00'
      );
      expect(rows[0]?.querySelector('[data-testid="position-pnl"]')?.textContent).toContain(
        '12.50%'
      );
      expect(rows[0]?.querySelector('[data-testid="position-day-change"]')?.textContent).toContain(
        '-1.25%'
      );
    });

    it('shows a verdict chip on a row that has a word, inside the row that links to the dossier', () => {
      const rowElement = withFeed([row({verdict: 'Wait'})]).querySelector(
        '[data-testid="position-row"]'
      );

      expect(rowElement?.tagName.toLowerCase()).toBe('a');
      expect(rowElement?.querySelector('[data-testid="verdict-chip"]')?.textContent?.trim()).toBe(
        'WAIT'
      );
    });

    it('says on the row what would turn its verdict BUY, when the API names a bar', () => {
      const element = withFeed([
        row({verdict: 'Wait', verdictNote: 'Turns BUY when structure reaches 50 (reads 39).'}),
      ]);

      expect(text(element, 'position-verdict-note')).toBe(
        'Turns BUY when structure reaches 50 (reads 39).'
      );
    });

    it('says nothing extra on a row with no bar to name', () => {
      expect(
        withFeed([row({verdict: 'Buy'})]).querySelector('[data-testid="position-verdict-note"]')
      ).toBeNull();
    });

    it('shows no chip on a row without a word', () => {
      expect(
        withFeed([row({verdict: null})]).querySelector('[data-testid="verdict-chip"]')
      ).toBeNull();
    });

    it('shows the current and average price per unit on a position row', () => {
      const element = withFeed([row({})]);

      expect(text(element, 'position-unit-price')).toBe('$400.00');
      expect(text(element, 'position-average-price')).toBe('$355.56');
    });

    it('keeps the current price and shows the placeholder when no average is known', () => {
      const element = withFeed([row({averagePrice: null})]);

      expect(text(element, 'position-unit-price')).toBe('$400.00');
      expect(text(element, 'position-average-price')).toBe('—');
    });

    it('leaves P&L and day change out when the feed has none', () => {
      const element = withFeed([row({pnlPercent: null, pnlUsd: null, dayChangePct: null})]);

      expect(element.querySelector('[data-testid="position-pnl"]')).toBeNull();
      expect(element.querySelector('[data-testid="position-day-change"]')).toBeNull();
    });

    it('lists cash as a Cash row and tucks hidden rows away', () => {
      const element = withFeed([
        row({symbol: 'USD', assetClass: 'cash'}),
        row({symbol: 'DUST', hiddenReason: 'small'}),
      ]);

      expect(element.querySelectorAll('[data-testid="cash-row"]')).toHaveLength(1);
      expect(
        element.querySelectorAll('[data-testid="hidden-rows"] [data-testid="position-row"]')
      ).toHaveLength(0);
    });

    it('keeps the summary rows when the base currency is not USD, so rows add up to the total', () => {
      const element = brokerage({positions: {ibkr: [row({})]}, baseCurrency: 'EUR'});

      expect(element.querySelectorAll('[data-testid="position-row"]')).toHaveLength(2);
      expect(element.querySelector('[data-testid="position-pnl"]')).toBeNull();
    });

    it('falls back to the summary rows when the feed has nothing for the provider', () => {
      const element = brokerage({positions: {binance: [row({})]}});

      expect(element.querySelectorAll('[data-testid="position-row"]')).toHaveLength(2);
    });
  });
});

describe('InstitutionDetailComponent hidden rows', () => {
  const mono = (accountId: string, balance: number, hiddenReason?: 'empty' | 'small') =>
    account(accountId, {
      bankName: 'Monobank',
      accountType: 'checking',
      accountNumberLast4: accountId.slice(-4),
      currency: accountId.toUpperCase(),
      provider: 'monobank',
      currentBalance: balance,
      balanceInBaseCurrency: balance,
      hiddenReason,
    });

  const cardsInstitution: Partial<Institution> = {
    provider: 'monobank',
    hiddenCount: 3,
    hiddenTotal: 0.4,
    accounts: [],
    cards: [
      {
        cardType: 'black',
        displayName: 'Black card',
        totalInBaseCurrency: 100.4,
        syncStatus: 'synced',
        accounts: [mono('uah', 100), mono('eur', 0.4, 'small'), mono('usd', 0, 'empty')],
      },
      {
        cardType: 'white',
        displayName: 'White card',
        totalInBaseCurrency: 0,
        syncStatus: 'synced',
        hiddenReason: 'empty',
        accounts: [mono('gbp', 0, 'empty')],
      },
    ],
  };

  const hiddenGroup = (element: HTMLElement): HTMLElement | null =>
    element.querySelector('[data-testid="hidden-rows"]');
  const rowsOf = (root: ParentNode | null): string[] =>
    Array.from(root?.querySelectorAll('[data-testid="account-row"]') ?? []).map(
      row => row.textContent?.replace(/\s+/g, ' ').trim() ?? ''
    );

  it('ends a bank with one collapsed row counting what it tucked away', () => {
    const {element} = render(cardsInstitution);

    expect(toggleIn(hiddenGroup(element))?.textContent).toContain('3 hidden · $0.40');
    expect(isOpen(hiddenGroup(element))).toBe(false);
  });

  it('lists only the visible rows and cards above it, and the hidden ones inside it', () => {
    const {element} = render(cardsInstitution);

    expect(element.textContent).toContain('Black card');
    expect(element.textContent?.split('3 hidden')[0]).not.toContain('White card');
    expect(rowsOf(element).filter(row => row.startsWith('UAH'))).toHaveLength(1);
    const hidden = rowsOf(hiddenGroup(element));
    expect(hidden).toHaveLength(3);
    expect(hidden.join('|')).toContain('Black card · EUR');
    expect(hidden.join('|')).toContain('White card · GBP');
  });

  it('shows no hidden row when nothing is hidden', () => {
    const {element} = render({accounts: [mono('uah', 100)]});

    expect(hiddenGroup(element)).toBeNull();
  });

  it('opens when this device left it open, and records the toggle', () => {
    const setInstitutionOpen = vi.fn();
    const {element} = render(cardsInstitution, {
      open: {'monobank:inst-1:hidden': true},
      setInstitutionOpen,
    });

    expect(isOpen(hiddenGroup(element))).toBe(true);

    toggleIn(hiddenGroup(element))?.click();
    expect(setInstitutionOpen).toHaveBeenCalledWith('monobank:inst-1:hidden', false);
  });

  it('groups a flat bank list and a broker the same way, by the API flag', () => {
    const {element} = render({
      hiddenCount: 1,
      hiddenTotal: 0,
      accounts: [mono('uah', 100), mono('eur', 0, 'empty')],
    });

    expect(rowsOf(hiddenGroup(element))).toHaveLength(1);
    expect(element.querySelectorAll('[data-testid="account-row"]')).toHaveLength(2);
  });
});

describe('InstitutionDetailComponent lifecycle notes on live rows', () => {
  const live = account('acc-1', {bankName: 'Revolut', accountType: 'credit'});

  it('shows the replaced-card line and the expiry line under the row', () => {
    const {element} = render(
      {accounts: [live]},
      {
        notes: {
          'acc-1': {
            expiry: 'Card expires 01/2027',
            replacement: 'New card •••• 1234 (replaced •••• 9312)',
          },
        },
      }
    );

    expect(text(element, 'account-replacement-note')).toContain(
      'New card •••• 1234 (replaced •••• 9312)'
    );
    expect(text(element, 'account-expiry-note')).toContain('Card expires 01/2027');
  });

  it('shows no note line for an account without one', () => {
    const {element} = render({accounts: [live]});

    expect(element.querySelector('[data-testid="account-row"]')).not.toBeNull();
    expect(element.querySelector('[data-testid="account-expiry-note"]')).toBeNull();
    expect(element.querySelector('[data-testid="account-replacement-note"]')).toBeNull();
  });
});

// An expired IBKR Flex token once marked the whole IBKR row as needing a reconnect.
describe('InstitutionDetailComponent side feed', () => {
  it('names a side feed that needs a new token on its own line, beside a synced institution', () => {
    const {element, fixture} = render({
      provider: 'ibkr',
      category: 'brokerage',
      sideFeeds: [
        {
          provider: 'ibkr-flex',
          name: 'IBKR Flex statement (trades and dividends)',
          syncStatus: 'reconnect_needed',
        },
      ],
    });
    const reconnect = vi.fn();
    fixture.componentInstance.reconnect.subscribe(reconnect);

    const line = element.querySelector('[data-testid="side-feed-line"]');
    expect(line?.textContent).toContain('IBKR Flex statement (trades and dividends)');
    expect(line?.textContent).toContain('needs a new token');
    line?.querySelector<HTMLButtonElement>('cmn-button button')?.click();
    expect(reconnect).toHaveBeenCalledWith(expect.objectContaining({provider: 'ibkr-flex'}));
    expect(element.querySelector('[data-testid="institution-problem"]')).toBeNull();
  });
});
