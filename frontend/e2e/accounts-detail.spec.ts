import {expect, test} from '@playwright/test';

import {INSTITUTION_ROW, mockAccounts, openInstitution} from './support/accounts-mocks';
import {mockApis} from './support/dossier-mocks';

// FIS-153: Accounts is a list with a detail, as the concept draws it: from 1280px the pane beside the
// list holds the unattended days until a row is chosen, then that institution; opening one never moves
// the list.
test.describe('Accounts detail at 1280px', () => {
  test.use({viewport: {width: 1280, height: 900}});

  test.beforeEach(async ({page}) => {
    await mockApis(page);
    await mockAccounts(page);
    await page.goto('/accounts/list');
  });

  test('keeps the unattended days in the pane until a row is chosen', async ({page}) => {
    const pane = page.getByTestId('accounts-pane-empty');

    await expect(pane.getByRole('heading', {name: 'Unattended days'})).toBeVisible();
    await expect(pane.getByTestId('accounts-unattended')).toContainText('Monzo');
    await expect(pane.getByTestId('accounts-unattended')).toContainText('23 days in a row');
    await expect(pane.getByTestId('accounts-unattended')).toContainText('41 days in a row');
  });

  test('opens the chosen institution in the pane without moving the list', async ({page}) => {
    const row = page.locator(INSTITUTION_ROW, {hasText: 'Interactive Brokers'});
    const before = await row.boundingBox();

    const detail = await openInstitution(page, 'Interactive Brokers');

    await expect(detail.getByTestId('institution-unattended')).toHaveText('41 days in a row');
    await expect(detail.getByTestId('position-row').first()).toBeVisible();
    await expect(page.getByTestId('accounts-pane-empty')).toHaveCount(0);
    expect(await row.boundingBox()).toEqual(before);
  });

  test('steps to the next institution with the arrow keys', async ({page}) => {
    await openInstitution(page, 'Monzo');

    await page.locator(INSTITUTION_ROW, {hasText: 'Monzo'}).getByRole('button').first().focus();
    await page.keyboard.press('ArrowDown');

    await expect(page.getByTestId('institution-detail-name')).toHaveText('Interactive Brokers');
  });
});
