import {expect, type Page, test} from '@playwright/test';

// #851: a EUR-base profile must see euro totals on the dashboard and the ledger header,
// never the hard-coded dollar sign the pages used to print above EUR rows.
const API = '**/api/v1';

const AUTH_RESPONSE = {
  user: {id: 'test-user-id', email: 'test@gmail.com', roles: ['Owner'], permissions: []},
  expiresAt: '2027-01-01T00:00:00Z',
};

function currentUtcMonthKey(): string {
  const now = new Date();
  return `${now.getUTCFullYear()}-${String(now.getUTCMonth() + 1).padStart(2, '0')}`;
}

const EUR_DASHBOARD = {
  aggregatedBalance: {EUR: 2000},
  totalNetWorthUsd: 2000,
  baseCurrency: 'EUR',
  accountCount: 1,
  accountsByType: {banking: 1},
  monthlyFlow: [
    {
      month: currentUtcMonthKey(),
      currency: 'EUR',
      inflow: 4000,
      outflow: 3100,
      net: 900,
      inflowUsd: 4000,
      outflowUsd: 3100,
      netUsd: 900,
      familySupportOutflowUsd: 0,
    },
  ],
  topCategories: [{category: 'FOOD_AND_DRINK', totalSpend: 800, percentOfTotal: 26}],
  lastSyncTimestamp: null,
};

const EUR_FIRE = {
  status: 'Projected',
  target: 930000,
  currentNetWorth: 2000,
  monthlySavings: 900,
  annualSpend: 37200,
  safeWithdrawalRate: 0.04,
  realAnnualReturn: 0.05,
  projectedDate: '2051-03-01',
  monthsToFire: 300,
  hasStaleSleeves: false,
  baseCurrency: 'EUR',
  realAnnualReturnRange: {low: 0.02, central: 0.05, high: 0.08},
  monthsToFireRange: {low: 240, central: 300, high: 380},
  earliestDate: '2046-03-01',
  latestDate: '2057-11-01',
  completeMonths: 3,
};

const EUR_PROJECTION = {
  status: 'Projected',
  horizonMonths: 12,
  currentNetWorth: 2000,
  monthlySavings: 900,
  completeMonths: 3,
  projectedNetWorth: {low: 12_960, central: 13_140, high: 13_320},
  realAnnualReturnRange: {low: 0.02, central: 0.05, high: 0.08},
  hasStaleSleeves: false,
  baseCurrency: 'EUR',
};

const EUR_TRANSACTIONS = {
  items: [
    {
      transactionId: 'tx-1',
      accountId: 'acc-1',
      bankName: 'AIB',
      currency: 'EUR',
      amount: 42,
      amountUsd: 45,
      date: '2026-10-01T10:00:00Z',
      postedDate: '2026-10-01T10:00:00Z',
      description: 'Synthetic groceries',
      transactionType: 'debit',
      merchantCategory: 'FOOD_AND_DRINK',
      isPending: false,
      createdAt: '2026-10-01T00:00:00Z',
      updatedAt: '2026-10-01T00:00:00Z',
    },
  ],
  totalCount: 1,
  hasMore: false,
};

const json = (body: unknown) => ({
  status: 200,
  contentType: 'application/json',
  body: JSON.stringify(body),
});

async function mockApis(page: Page): Promise<void> {
  await page.route(`${API}/auth/me`, route => route.fulfill(json(AUTH_RESPONSE)));
  await page.route(`${API}/auth/refresh`, route => route.fulfill(json(AUTH_RESPONSE)));
  await page.route(`${API}/dashboard/aggregated**`, route => route.fulfill(json(EUR_DASHBOARD)));
  await page.route(`${API}/dashboard/spending-summary**`, route =>
    route.fulfill(
      json({
        outflow: 3100,
        currency: 'EUR',
        topCategory: 'GROCERIES',
        categories: [{category: 'GROCERIES', amount: 3100}],
      })
    )
  );
  await page.route(`${API}/net-worth/history**`, route =>
    route.fulfill(json({snapshots: [], hasHistory: false}))
  );
  await page.route(`${API}/wealth/fire`, route => route.fulfill(json(EUR_FIRE)));
  await page.route(`${API}/wealth/projection`, route => route.fulfill(json(EUR_PROJECTION)));
  await page.route(`${API}/categories`, route => route.fulfill(json([])));
  await page.route(`${API}/accounts`, route =>
    route.fulfill(
      json({accounts: [{accountId: 'acc-1', bankName: 'AIB', accountNumberLast4: '1111'}]})
    )
  );
  await page.route(`${API}/accounts/transactions**`, route =>
    route.fulfill(json(EUR_TRANSACTIONS))
  );
}

test.describe('Base-currency totals (#851)', () => {
  test.beforeEach(async ({page}) => {
    await mockApis(page);
  });

  test('dashboard totals are in euros', async ({page}) => {
    await page.goto('/dashboard');

    const spending = page.getByRole('link', {name: /view spending details/i});
    await expect(spending).toContainText('€3,100.00');
    await expect(spending).not.toContainText('$');
    await expect(page.getByRole('link', {name: /view income details/i})).toContainText('€4,000.00');
    await expect(page.getByTestId('net-worth-value')).toContainText('€2,000.00');
    await expect(page.getByTestId('net-worth-value')).not.toContainText('$');
  });

  test('FIRE card states its arithmetic in euros', async ({page}) => {
    await page.goto('/dashboard/breakdown');

    const assumptions = page.getByTestId('fire-assumptions');
    await expect(assumptions).toContainText('Target €930,000.00');
    await expect(assumptions).toContainText('€37,200.00');
    await expect(assumptions).toContainText('€2,000.00 net worth');
    await expect(assumptions).toContainText('€900.00 a month');
    await expect(assumptions).not.toContainText('$');
  });

  test('twelve-month projection and its assumptions read in euros', async ({page}) => {
    await page.goto('/dashboard/breakdown');

    const line = page.getByTestId('net-worth-projection');
    await expect(line).toContainText('€13,140');
    await expect(line).toContainText('€12,960 to €13,320');
    const assumptions = page.getByTestId('net-worth-projection-assumptions');
    await expect(assumptions).toContainText('€2,000 net worth plus €900 a month');
    await expect(line).not.toContainText('$');
    await expect(assumptions).not.toContainText('$');
  });

  test('ledger header reads in euros above the EUR rows', async ({page}) => {
    await page.goto('/transactions');

    await expect(page.getByTestId('ledger-row')).toHaveCount(1);
    const lead = page.getByTestId('ledger-lead');
    await expect(lead).toContainText('Spent this month');
    await expect(page.getByTestId('ledger-summary')).toHaveText('€3,100.00');
    await expect(lead).not.toContainText('$');
  });
});
