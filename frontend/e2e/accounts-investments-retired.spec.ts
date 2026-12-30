import {expect, test} from '@playwright/test';

import {INSTITUTION_ROW, mockAccounts, WEALTH_SUMMARY_FULL} from './support/accounts-mocks';
import {mockApis} from './support/dossier-mocks';
import {holdGet} from './support/visual-baseline';

// The Investments tab is retired: Accounts is the one inventory, and old links land on it.
const SHOTS_DIR = process.env['RETIRED_INVESTMENTS_SHOTS'];

test.describe('Retired Investments tab', () => {
  test.beforeEach(async ({page}) => {
    await mockApis(page);
    await mockAccounts(page);
  });

  for (const from of ['/accounts/investments', '/investments']) {
    test(`${from} redirects to Accounts`, async ({page}) => {
      await page.goto(from);

      await expect(page).toHaveURL(/\/accounts\/list$/);
      await expect(page.getByRole('navigation', {name: 'Accounts view'})).toHaveCount(0);
    });
  }

  test('?provider= opens that institution, its row scrolled into view, with P&L on its rows', async ({
    page,
  }) => {
    // Held until the skeleton shows, as on a slow load: cmn-async-state then keeps the loaded rows out of the
    // page for the skeleton's minimum display, and the link must still land on them.
    const summary = await holdGet(page, 'wealth/summary', WEALTH_SUMMARY_FULL);
    await page.goto('/accounts/investments?provider=ibkr');
    await expect(page.getByTestId('accounts-skeleton')).toBeVisible();
    summary.release();

    await expect(page).toHaveURL(/\/accounts\/list\?provider=ibkr$/);
    const detail = page.getByTestId('institution-detail');
    await expect(detail.getByTestId('institution-detail-name')).toHaveText('Interactive Brokers');
    await expect(detail.getByTestId('position-row').first()).toBeInViewport();
    await expect(detail.getByTestId('position-pnl').first()).toContainText('%');
    if (SHOTS_DIR) {
      await page.screenshot({path: `${SHOTS_DIR}/accounts-provider-deep-link.png`});
    }
  });

  test('the command palette no longer lists Investments', async ({page}) => {
    await page.goto('/accounts/list');
    await expect(page.locator(INSTITUTION_ROW).first()).toBeVisible();
    await page.keyboard.press('Control+k');

    const palette = page.getByRole('dialog');
    await expect(palette.getByText('Transactions')).toBeVisible();
    await expect(palette.getByText('Investments')).toHaveCount(0);
  });
});
