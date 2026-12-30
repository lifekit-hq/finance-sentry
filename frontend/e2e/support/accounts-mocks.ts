import {expect, type Locator, type Page} from '@playwright/test';

import {BROKERAGE_HOLDINGS} from './dossier-mocks';
import {mockGet} from './visual-baseline';

/** An institution's row on Accounts; it opens the institution in the pane from 1280px and a sheet below. */
export const INSTITUTION_ROW = '[data-testid="institution-row"]';

/** Opens an institution from its row and returns its detail, in the pane or the sheet alike. */
export async function openInstitution(page: Page, name: string): Promise<Locator> {
  await page.locator(INSTITUTION_ROW, {hasText: name}).getByRole('button').first().click();
  const detail = page.getByTestId('institution-detail');
  await expect(detail.getByTestId('institution-detail-name')).toHaveText(name);
  return detail;
}

/** A sleeve's performance panel is closed until opened; the first toggle under its row is the panel's own. */
export async function openGrowth(page: Page, sleeve: 'brokerage' | 'crypto'): Promise<void> {
  const toggle = page
    .getByTestId(`${sleeve}-section-growth`)
    .locator('button[aria-controls]')
    .first();
  await toggle.click();
}

const SYNCED_AT = '2026-09-15T10:00:00Z';

function account(
  accountId: string,
  bankName: string,
  accountType: string,
  last4: string,
  provider: string,
  category: 'banking' | 'brokerage' | 'crypto',
  balance: number
): Record<string, unknown> {
  return {
    accountId,
    bankName,
    accountType,
    accountNumberLast4: last4,
    currency: 'USD',
    provider,
    category,
    currentBalance: balance,
    balanceInBaseCurrency: balance,
    syncStatus: 'synced',
    lastSyncTimestamp: SYNCED_AT,
  };
}

function institution(
  institutionId: string,
  provider: string,
  name: string,
  category: 'banking' | 'brokerage' | 'crypto',
  accounts: Record<string, unknown>[]
): Record<string, unknown> {
  return {
    institutionId,
    provider,
    name,
    category,
    totalInBaseCurrency: accounts.reduce((sum, a) => sum + Number(a['balanceInBaseCurrency']), 0),
    syncStatus: 'synced',
    lastSyncTimestamp: SYNCED_AT,
    lastSuccessfulSyncTimestamp: SYNCED_AT,
    accounts,
    cards: null,
  };
}

function section(
  category: 'banking' | 'brokerage' | 'crypto',
  institutions: Record<string, unknown>[]
): Record<string, unknown> {
  return {
    category,
    totalInBaseCurrency: institutions.reduce((sum, i) => sum + Number(i['totalInBaseCurrency']), 0),
    institutionCount: institutions.length,
    institutions,
  };
}

const MONZO_CURRENT = 4200;
const MONZO_SAVINGS = 7800;
const AAPL_VALUE = 17500;
const MSFT_VALUE = 21000;
const BTC_VALUE = 3200;

function streak(
  provider: string,
  kind: string,
  id: string,
  currentDays: number
): Record<string, unknown> {
  return {
    provider,
    kind,
    id,
    currentDays,
    longestDays: currentDays,
    lastResetReason: null,
    lastResetOn: null,
    trackedSince: '2026-08-01',
    awaitingReconsent: false,
    meetsTarget: currentDays >= 30,
  };
}

/** The unattended days `GET /sync-streaks` reports: banks per account, brokers and exchanges per credential. */
export const SYNC_STREAKS = {
  asOf: '2026-09-15',
  targetDays: 30,
  allMeetTarget: false,
  accounts: [
    streak('truelayer', 'BankAccount', 'acc-monzo', 23),
    streak('truelayer', 'BankAccount', 'acc-monzo-sv', 23),
    streak('ibkr', 'IBKRCredential', 'cred-ibkr', 41),
    streak('binance', 'BinanceCredential', 'cred-binance', 12),
  ],
};

export const WEALTH_SUMMARY_FULL = {
  totalNetWorth: 53700,
  baseCurrency: 'USD',
  appliedFilters: {category: null, provider: null},
  categories: [
    section('banking', [
      institution('monzo-1', 'truelayer', 'Monzo', 'banking', [
        account('acc-monzo', 'Monzo', 'Current', '4821', 'truelayer', 'banking', MONZO_CURRENT),
        account('acc-monzo-sv', 'Monzo', 'Savings', '9034', 'truelayer', 'banking', MONZO_SAVINGS),
      ]),
    ]),
    section('brokerage', [
      institution('ibkr-1', 'ibkr', 'Interactive Brokers', 'brokerage', [
        account(
          'acc-aapl',
          'Interactive Brokers',
          'Stock',
          'AAPL',
          'ibkr',
          'brokerage',
          AAPL_VALUE
        ),
        account(
          'acc-msft',
          'Interactive Brokers',
          'Stock',
          'MSFT',
          'ibkr',
          'brokerage',
          MSFT_VALUE
        ),
      ]),
    ]),
    section('crypto', [
      institution('binance-1', 'binance', 'Binance', 'crypto', [
        account('acc-btc', 'Binance', 'Spot', 'BTC', 'binance', 'crypto', BTC_VALUE),
      ]),
    ]),
  ],
};

export const CRYPTO_HOLDINGS_FULL = {
  provider: 'binance',
  syncedAt: SYNCED_AT,
  isStale: false,
  holdings: [
    {
      asset: 'BTC',
      freeQuantity: 0.04,
      lockedQuantity: 0,
      usdValue: 2600,
      provider: 'binance',
      isFiat: false,
    },
    {
      asset: 'ETH',
      freeQuantity: 0.2,
      lockedQuantity: 0,
      usdValue: 600,
      provider: 'binance',
      isFiat: false,
    },
  ],
  totalUsdValue: 3200,
};

/** The Home investments card's contributions-vs-growth split, from the day the value history starts. */
export const BROKERAGE_GROWTH = {
  seriesStart: '2026-06-30',
  from: '2026-06-30',
  to: '2026-09-14',
  startValue: 31200,
  endValue: 38500,
  contributed: 4000,
  newlyLinked: 0,
  growth: 3300,
  income: 120,
  fees: 8,
  taxes: 18,
  moneyWeightedReturn: 0.0994,
  timeWeightedReturn: 0.0712,
  sourcesWithoutFlows: [],
  headline: {
    amount: 3300,
    percent: 9.94,
    method: 'MODIFIED_DIETZ',
    scope: 'sleeve:brokerage',
    window: {from: '2026-06-30', to: '2026-09-14'},
    quality: 'COMPLETE',
    reasons: [],
    currency: 'USD',
  },
  currency: 'USD',
};

/**
 * The brokerage sleeve's capital in the window with its realized and unrealized P&L: realized is complete, unrealized
 * covers 2 of 3 positions (one has no verified basis), so it keeps its amount, drops its percent and names the rest.
 */
export const BROKERAGE_PNL = {
  from: '2026-06-30',
  to: '2026-09-14',
  netDepositedUsd: 35200,
  sourcesWithoutFlows: [],
  realized: {
    usd: 1240,
    percentOfNetDeposited: 3.52,
    status: 'COMPLETE',
    measured: 2,
    total: 2,
    coverage: null,
    unavailableSymbols: [],
  },
  unrealized: {
    usd: 2310,
    percentOfNetDeposited: null,
    status: 'PARTIAL',
    measured: 2,
    total: 3,
    coverage: 0.78,
    unavailableSymbols: ['KYIV'],
  },
  currency: 'USD',
};

/** The crypto venues' contributions-vs-growth split; no time-weighted return measured yet. */
export const CRYPTO_GROWTH = {
  ...BROKERAGE_GROWTH,
  startValue: 2600,
  endValue: 3200,
  contributed: 500,
  growth: 100,
  income: 12,
  fees: 4,
  taxes: 0,
  moneyWeightedReturn: 0.0352,
  timeWeightedReturn: null,
  headline: {...BROKERAGE_GROWTH.headline, amount: 100, percent: 3.52, scope: 'sleeve:crypto'},
};

/** The brokerage book against SPY over the four lookback windows (P2 reads the longest measured). */
export const RISK_PICTURE = {
  from: '2026-01-31',
  to: '2026-09-30',
  monthsObserved: 8,
  betaMonths: 8,
  volatility: {value: 0.182, reason: null},
  maxDrawdown: {value: 0.214, reason: null},
  beta: {value: 1.31, reason: null},
  drawdownTolerance: null,
  top1Symbol: 'DRAM',
  top1Weight: 0.378,
  top3Symbols: ['DRAM', 'BTC', 'VWCE'],
  top3Weight: 0.71,
  cryptoShare: 0.19,
  positionFlag: 0.3,
  top1OverFlag: true,
};

export const BOOK_PERFORMANCE = {
  periods: [
    {
      period: 2,
      bookTwr: 0.031,
      spyTwr: 0.024,
      delta: 0.007,
      bookTwrFrom: '2026-06-14',
      bookTwrTo: '2026-09-14',
      bookTwrReasons: [],
      bookTwrQuality: 'COMPLETE',
    },
    {
      period: 3,
      bookTwr: 0.1251,
      spyTwr: 0.1532,
      delta: -0.0281,
      qqqTwr: 0.1874,
      qqqDelta: -0.0623,
      bookTwrFrom: '2025-09-14',
      bookTwrTo: '2026-09-14',
      bookTwrReasons: [],
      bookTwrQuality: 'COMPLETE',
    },
  ],
  asOf: '2026-09-14',
};

// The stored benchmark-relative record (money-semantics §10): the equities sleeve flagged for sustained underperformance.
const TRACK_RECORD = {
  asOf: '2026-09-14T00:00:00Z',
  benchmarkTicker: 'SPY',
  rule: {thresholdPct: 5, sustainedRuns: 4, window: 'ThreeMonths', cadence: 'weekly'},
  rows: [
    {
      scope: 'Sleeve',
      scopeKey: 'Equities',
      label: 'Equities',
      window: 'ThreeMonths',
      covered: true,
      excessReturnPct: -6.2,
      underperformingRuns: 5,
      sustainedUnderperformance: true,
    },
  ],
};

/**
 * The accounts page reads the wealth summary and both holdings feeds; its brokerage and crypto sections
 * also read both growth splits, the brokerage P&L split and the book against SPY and QQQ. */
export async function mockAccounts(page: Page): Promise<void> {
  await mockGet(page, 'wealth/summary', WEALTH_SUMMARY_FULL);
  await mockGet(page, 'brokerage/holdings', BROKERAGE_HOLDINGS);
  await mockGet(page, 'crypto/holdings', CRYPTO_HOLDINGS_FULL);
  await mockGet(page, 'wealth/brokerage/growth', BROKERAGE_GROWTH);
  await mockGet(page, 'wealth/crypto/growth', CRYPTO_GROWTH);
  await mockGet(page, 'wealth/brokerage/pnl', BROKERAGE_PNL);
  await mockGet(page, 'radar/book-performance', BOOK_PERFORMANCE);
  await mockGet(page, 'radar/risk-picture', RISK_PICTURE);
  await mockGet(page, 'research/theses/track-record', TRACK_RECORD);
  await mockGet(page, 'sync-streaks', SYNC_STREAKS);
}
