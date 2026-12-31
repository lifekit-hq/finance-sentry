import {expect, type Page, test} from '@playwright/test';

// Origin-agnostic glob — see dashboard-drilldown.spec.ts for why the dev apiBaseUrl is not used.
const API = '**/api/v1';

const AUTH_RESPONSE = {
  user: {
    id: 'test-user-id',
    email: 'test@gmail.com',
    roles: ['Owner'],
    permissions: ['connections.manage'],
  },
  expiresAt: '2027-01-01T00:00:00Z',
};

// The merchant line names the month it counts from, and the year only when it is not this one.
const NOW = new Date('2026-12-15T12:00:00Z');
const STAMP = '2026-12-14T17:40:00Z';

const TESCO = {
  transactionId: 't-tesco',
  accountId: 'acc-monzo',
  bankName: 'Monzo',
  currency: 'EUR',
  amount: 42.1,
  amountUsd: 45.2,
  date: STAMP,
  postedDate: STAMP,
  description: 'Tesco',
  transactionType: 'debit',
  merchantCategory: 'FOOD_AND_DRINK',
  isPending: false,
  createdAt: STAMP,
  updatedAt: STAMP,
};

const CATEGORIES = [
  {key: 'INCOME', label: 'Income', sortOrder: 1, changeGroup: 'fixed'},
  {key: 'FOOD_AND_DRINK', label: 'Food and drink', sortOrder: 2, changeGroup: 'daily'},
  {key: 'ENTERTAINMENT', label: 'Entertainment', sortOrder: 3, changeGroup: 'daily'},
  {key: 'TRAVEL', label: 'Travel', sortOrder: 4, changeGroup: 'other'},
];

const json = (body: unknown) => ({
  status: 200,
  contentType: 'application/json',
  body: JSON.stringify(body),
});

/** Answers the ledger's reads, and records each Change category the page sends. */
async function mockLedger(page: Page): Promise<string[]> {
  const filed: string[] = [];
  let category = TESCO.merchantCategory;
  await page.route(`${API}/auth/me`, route => route.fulfill(json(AUTH_RESPONSE)));
  await page.route(`${API}/auth/refresh`, route => route.fulfill(json(AUTH_RESPONSE)));
  await page.route(`${API}/categories`, route => route.fulfill(json(CATEGORIES)));
  await page.route(`${API}/accounts/transactions**`, route =>
    route.fulfill(
      json({items: [{...TESCO, merchantCategory: category}], totalCount: 1, hasMore: false})
    )
  );
  await page.route(`${API}/dashboard/spending-summary**`, route =>
    route.fulfill(
      json({
        outflow: 42.1,
        currency: 'EUR',
        topCategory: category,
        categories: [{category, amount: 42.1}],
        notSpendingIds: [],
        inflow: 3200,
      })
    )
  );
  await page.route(`${API}/dashboard/merchant-spend**`, route =>
    route.fulfill(
      json({direction: 'out', amount: 126.3, currency: 'EUR', count: 3, from: '2026-10-01'})
    )
  );
  // Registered last, so it answers the PUT before the ledger's GET glob above sees it.
  await page.route(`${API}/accounts/transactions/*/category`, async route => {
    const previous = category;
    category = (route.request().postDataJSON() as {category: string}).category;
    filed.push(category);
    await route.fulfill(
      json({
        transactionId: TESCO.transactionId,
        previousCategory: previous,
        category,
        changed: true,
      })
    );
  });
  return filed;
}

test.describe('Transactions detail — money in, merchant line and Change category', () => {
  test.use({viewport: {width: 1280, height: 900}});

  test('the lead names money in, and the detail files the row under another category with Undo', async ({
    page,
  }) => {
    await page.clock.install({time: NOW});
    const filed = await mockLedger(page);
    await page.goto('/transactions');

    await expect(page.getByTestId('ledger-inflow')).toHaveText('€3,200.00 came in');

    await page.getByTestId('ledger-row').filter({hasText: 'Tesco'}).getByRole('button').click();
    await expect(page.getByTestId('detail-merchant-label')).toHaveText(
      'At this merchant since October'
    );
    await expect(page.getByTestId('detail-merchant-spend')).toHaveText('€126.30 across 3 payments');

    await page.getByRole('button', {name: 'Change category'}).click();
    const menu = page.getByRole('menu');
    await expect(menu.getByRole('menuitem')).toHaveText(['Entertainment']);
    await menu.getByRole('menuitem', {name: 'Entertainment'}).click();

    expect(filed).toEqual(['ENTERTAINMENT']);
    await expect(page.getByTestId('drawer-category-link')).toHaveText('Entertainment');
    await expect(page.getByText('Filed under Entertainment')).toBeVisible();

    await page.getByRole('button', {name: 'Undo'}).click();
    await expect(page.getByTestId('drawer-category-link')).toHaveText('Food and drink');
    expect(filed).toEqual(['ENTERTAINMENT', 'FOOD_AND_DRINK']);
  });
});
