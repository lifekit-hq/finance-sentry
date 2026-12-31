import {expect, type Page, test} from '@playwright/test';

import {INSTITUTION_ROW, mockAccounts, openGrowth, openInstitution} from './support/accounts-mocks';
import {API, mockApis} from './support/dossier-mocks';
import {mockGet} from './support/visual-baseline';

const PHONES = {
  'iPhone SE 375x812': {width: 375, height: 812},
  'iPhone 390x844': {width: 390, height: 844},
  'iPhone Plus 402x874': {width: 402, height: 874},
} as const;
const THREE_DAYS_MS = 3 * 24 * 60 * 60 * 1000;
const FROZEN_SINCE = new Date(Date.now() - THREE_DAYS_MS).toISOString();
const SYNCED_AT = new Date().toISOString();
const MAX_SCREENS = 2;
const HIT_TARGET_HALF_PX = 22;
const PIN_SCROLL_PX = 40;

function position(
  id: string,
  symbol: string,
  quantity: number,
  value: number,
  category: 'brokerage' | 'crypto',
  provider: string
): Record<string, unknown> {
  return {
    accountId: id,
    bankName: provider,
    accountType: category,
    accountNumberLast4: symbol.slice(0, 4),
    currency: symbol,
    symbol,
    provider,
    category,
    currentBalance: quantity,
    balanceInBaseCurrency: value,
    syncStatus: 'synced',
    lastSyncTimestamp: SYNCED_AT,
  };
}

function institution(
  id: string,
  provider: string,
  name: string,
  category: 'banking' | 'brokerage' | 'crypto',
  total: number,
  accounts: Record<string, unknown>[],
  syncStatus = 'synced'
): Record<string, unknown> {
  return {
    institutionId: id,
    provider,
    name,
    category,
    totalInBaseCurrency: total,
    syncStatus,
    lastSyncTimestamp: SYNCED_AT,
    lastSuccessfulSyncTimestamp: syncStatus === 'synced' ? SYNCED_AT : FROZEN_SINCE,
    accounts,
    cards: null,
  };
}

const AIB_BALANCE = 2400;
const GOOGL_VALUE = 6800;
const BTC_VALUE = 3200;

const SUMMARY = {
  totalNetWorth: AIB_BALANCE + GOOGL_VALUE + BTC_VALUE,
  baseCurrency: 'USD',
  appliedFilters: {category: null, provider: null},
  categories: [
    {
      category: 'banking',
      totalInBaseCurrency: AIB_BALANCE,
      institutionCount: 1,
      institutions: [
        institution(
          'aib-1',
          'truelayer',
          'AIB',
          'banking',
          AIB_BALANCE,
          [
            {
              accountId: 'acc-aib',
              bankName: 'AIB',
              accountType: 'current',
              accountNumberLast4: '4821',
              currency: 'USD',
              provider: 'truelayer',
              category: 'banking',
              currentBalance: AIB_BALANCE,
              balanceInBaseCurrency: AIB_BALANCE,
              syncStatus: 'reauth_required',
              lastSyncTimestamp: FROZEN_SINCE,
            },
          ],
          'reauth_required'
        ),
      ],
    },
    {
      category: 'brokerage',
      totalInBaseCurrency: GOOGL_VALUE,
      institutionCount: 1,
      institutions: [
        institution('ibkr-1', 'ibkr', 'Interactive Brokers', 'brokerage', GOOGL_VALUE, [
          position('p-googl', 'GOOGL', 40, GOOGL_VALUE, 'brokerage', 'ibkr'),
        ]),
      ],
    },
    {
      category: 'crypto',
      totalInBaseCurrency: BTC_VALUE,
      institutionCount: 1,
      institutions: [
        institution('binance-1', 'binance', 'Binance', 'crypto', BTC_VALUE, [
          position('p-btc', 'BTC', 0.0812, BTC_VALUE, 'crypto', 'binance'),
        ]),
      ],
    },
  ],
};

const MANY_IBKR = 14;
const MANY_BINANCE = 9;

// The shape that made the page long: a broker and an exchange with a full portfolio each.
function heavySummary(): typeof SUMMARY {
  const positions = (count: number, prefix: string, category: 'brokerage' | 'crypto', p: string) =>
    Array.from({length: count}, (_, i) =>
      position(`${prefix}-${i}`, `${prefix}${i}`.toUpperCase(), 1, 100, category, p)
    );
  const [banking, brokerage, crypto] = SUMMARY.categories;
  return {
    ...SUMMARY,
    categories: [
      banking,
      {
        ...brokerage,
        institutions: [
          institution(
            'ibkr-1',
            'ibkr',
            'Interactive Brokers',
            'brokerage',
            MANY_IBKR * 100,
            positions(MANY_IBKR, 'sym', 'brokerage', 'ibkr')
          ),
        ],
      },
      {
        ...crypto,
        institutions: [
          institution(
            'binance-1',
            'binance',
            'Binance',
            'crypto',
            MANY_BINANCE * 100,
            positions(MANY_BINANCE, 'coin', 'crypto', 'binance')
          ),
        ],
      },
    ],
  };
}

async function openAccounts(page: Page, summary: unknown = SUMMARY): Promise<void> {
  await mockApis(page);
  await mockAccounts(page);
  await mockGet(page, 'wealth/summary', summary);
  await page.route(`${API}/alerts/unread-count`, route =>
    route.fulfill({contentType: 'application/json', body: JSON.stringify({count: 0})})
  );
  await page.goto('/accounts/list');
}

for (const [name, viewport] of Object.entries(PHONES)) {
  test.describe(`accounts on a phone (${name})`, () => {
    test.use({viewport, hasTouch: true, isMobile: true});

    test('warns on the stopped bank row, and says the problem once in its sheet with Reconnect', async ({
      page,
    }) => {
      await openAccounts(page);

      const row = page.locator(INSTITUTION_ROW).nth(0);
      await expect(row.getByTestId('row-warning')).toHaveText('Stopped 3d ago');
      await expect(row.getByRole('button', {name: 'Reconnect', exact: true})).toHaveCount(0);

      const detail = await openInstitution(page, 'AIB');
      const problem = detail.getByTestId('institution-problem');
      await expect(problem).toContainText('AIB stopped syncing');
      await expect(problem.getByRole('button', {name: 'Reconnect AIB'})).toBeVisible();
      await expect(detail.getByText('Reconnect needed')).toHaveCount(0);
    });

    test('shows one row per institution, with a status dot on every avatar and no sideways scroll', async ({
      page,
    }) => {
      await openAccounts(page);

      await expect(page.getByTestId('section-subtotal').first()).toBeVisible();
      const rows = page.locator(INSTITUTION_ROW);
      await expect(rows).toHaveCount(3);
      await expect(rows.nth(1)).toContainText('Interactive Brokers');
      await expect(rows.nth(1)).toContainText('1 position');
      await expect(rows.nth(1).getByTestId('institution-total')).toHaveText('$6,800.00');
      await expect(rows.nth(2)).toContainText('1 asset');
      await expect(page.getByTestId('avatar-status')).toHaveCount(3);
      // A healthy row says when it last synced.
      await expect(rows.nth(1)).toContainText('Synced');

      const overflow = await page
        .locator('cmn-page-scroll')
        .evaluate(el => el.scrollWidth - el.clientWidth);
      expect(overflow).toBeLessThanOrEqual(0);
    });

    test('opens a broker in a sheet with value-first positions and no link out', async ({page}) => {
      await openAccounts(page);

      const detail = await openInstitution(page, 'Interactive Brokers');

      const row = detail.getByTestId('position-row').first();
      await expect(row).toBeVisible();
      await expect(row.getByTestId('position-ticker')).toHaveText('MSFT');
      await expect(row.getByTestId('position-quantity')).toHaveText('5');
      await expect(row.getByTestId('position-value')).toHaveText('$21,000.00');
      await expect(detail.getByTestId('institution-investments-link')).toHaveCount(0);
    });

    test("gives the sheet's actions menu a 44px hit target", async ({page}) => {
      await openAccounts(page);

      const detail = await openInstitution(page, 'Interactive Brokers');
      const menu = detail.getByRole('button', {name: 'Actions for Interactive Brokers'});
      await expect(menu).toBeVisible();
      // The sheet slides up as it opens: probe once it has come to rest.
      await page.waitForFunction(() =>
        document.getAnimations().every(animation => animation.playState !== 'running')
      );
      const covered = await menu.evaluate((el, edge) => {
        const r = el.getBoundingClientRect();
        const cx = r.x + r.width / 2;
        const cy = r.y + r.height / 2;
        return [
          [-edge, 0],
          [edge, 0],
          [0, -edge],
          [0, edge],
        ].every(([dx, dy]) => {
          const hit = document.elementFromPoint(cx + (dx ?? 0), cy + (dy ?? 0));
          return hit !== null && el.contains(hit);
        });
      }, HIT_TARGET_HALF_PX - 1);
      expect(covered).toBe(true);
    });

    test('keeps the section header pinned while its rows scroll under it', async ({page}) => {
      await openAccounts(page, heavySummary());
      // A row list this short cannot scroll past its header; the opened performance panel makes the section tall.
      await openGrowth(page, 'brokerage');
      const header = page.locator('cmn-list-section h2').nth(1);
      await expect(header).toBeVisible();

      // On a phone the page scrolls as one, in the shell's main.
      const region = page.locator('cmn-app-layout main');
      const pinnedAt = async (scrollTop: number): Promise<number> => {
        const reached = await region.evaluate((el, top) => {
          el.scrollTop = top;
          return el.scrollTop;
        }, scrollTop);
        expect(reached).toBeCloseTo(scrollTop, 0);
        return (await header.boundingBox())?.y ?? -1;
      };
      const regionTop = (await region.boundingBox())?.y ?? 0;
      const naturalY = await pinnedAt(0);
      const offset = Math.round(naturalY - regionTop);
      const before = await pinnedAt(offset);
      const after = await pinnedAt(offset + PIN_SCROLL_PX);
      expect(before).toBeLessThan(naturalY - PIN_SCROLL_PX);
      expect(Math.abs(after - before)).toBeLessThanOrEqual(1);
    });

    test('keeps a 23-position portfolio within two screens', async ({page}) => {
      await openAccounts(page, heavySummary());
      await expect(page.locator(INSTITUTION_ROW).nth(1)).toBeVisible();

      const screens = await page.evaluate(
        () => document.documentElement.scrollHeight / window.innerHeight
      );
      expect(screens).toBeLessThanOrEqual(MAX_SCREENS);
    });
  });
}
