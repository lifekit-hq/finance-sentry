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

const TIMESTAMPS = '2026-10-05T00:00:00Z';

function tx(id: string, description: string, date: string): Record<string, unknown> {
  return {
    transactionId: id,
    accountId: 'acc-1',
    bankName: 'AIB',
    currency: 'EUR',
    amount: 10,
    amountUsd: 11,
    date,
    postedDate: date,
    description,
    transactionType: 'debit',
    merchantCategory: null,
    isPending: false,
    createdAt: TIMESTAMPS,
    updatedAt: TIMESTAMPS,
  };
}

const json = (body: unknown) => ({
  status: 200,
  contentType: 'application/json',
  body: JSON.stringify(body),
});

const quickChip = (page: Page, id: string) =>
  page.getByTestId(`ledger-quick-${id}`).getByRole('button');

async function mockLedger(page: Page): Promise<void> {
  await page.route(`${API}/auth/me`, route => route.fulfill(json(AUTH_RESPONSE)));
  await page.route(`${API}/auth/refresh`, route => route.fulfill(json(AUTH_RESPONSE)));
  // Stand-in for the backend: honour from/to the way the real endpoint does.
  await page.route(`${API}/accounts/transactions**`, route => {
    const url = new URL(route.request().url());
    const from = url.searchParams.get('from');
    const to = url.searchParams.get('to');
    const all = [
      tx('old', 'Synthetic old row', '2020-01-15'),
      tx('now', 'Synthetic current row', new Date().toISOString().slice(0, 10)),
    ];
    const items = all.filter(
      t => (!from || String(t.date) >= from) && (!to || String(t.date) <= to)
    );
    return route.fulfill(json({items, totalCount: items.length, hasMore: false}));
  });
}

test.describe('Transaction ledger — period filter', () => {
  test.beforeEach(async ({page}) => {
    await mockLedger(page);
  });

  test('opens on This month, and the chip turned off again shows all time', async ({page}) => {
    await page.goto('/transactions');
    await expect(page).toHaveURL(/\/transactions\?from=\d{4}-\d{2}-01&to=\d{4}-\d{2}-\d{2}$/);
    await expect(page.getByTestId('ledger-row')).toHaveCount(1);
    await expect(page.getByText('Synthetic current row')).toBeVisible();
    await expect(quickChip(page, 'this-month')).toHaveAttribute('aria-pressed', 'true');
    // The chip shows the period, so no dismissible chip repeats it.
    await expect(page.getByRole('button', {name: /^Remove Period:/})).toHaveCount(0);

    await quickChip(page, 'this-month').click();
    await expect(page.getByTestId('ledger-row')).toHaveCount(2);
    await expect(page).toHaveURL(/\/transactions$/);
    await expect(quickChip(page, 'this-month')).toHaveAttribute('aria-pressed', 'false');

    await quickChip(page, 'last-month').click();
    await expect(quickChip(page, 'last-month')).toHaveAttribute('aria-pressed', 'true');
    await expect(page).toHaveURL(/from=\d{4}-\d{2}-01&to=\d{4}-\d{2}-\d{2}/);
    await expect(page.getByText('Synthetic current row')).toHaveCount(0);
  });

  test('a link that carries a filter keeps the ledger it asked for', async ({page}) => {
    await page.goto('/transactions?q=Synthetic');
    await expect(page.getByTestId('ledger-row')).toHaveCount(2);
    await expect(page).not.toHaveURL(/from=/);
    await expect(quickChip(page, 'this-month')).toHaveAttribute('aria-pressed', 'false');
  });

  test('a custom range selects no quick chip and keeps its Dates chip', async ({page}) => {
    await page.goto('/transactions?from=2020-01-01&to=2020-01-31');
    await expect(page.getByTestId('ledger-row')).toHaveCount(1);
    await expect(quickChip(page, 'this-month')).toHaveAttribute('aria-pressed', 'false');
    await expect(quickChip(page, 'last-month')).toHaveAttribute('aria-pressed', 'false');
    await expect(page.getByRole('button', {name: /^Remove Dates:/})).toBeVisible();

    // Clearing the dates clears the chip and restores the full list.
    await page.getByRole('button', {name: /^Remove Dates:/}).click();
    await expect(page.getByTestId('ledger-row')).toHaveCount(2);
  });
});
