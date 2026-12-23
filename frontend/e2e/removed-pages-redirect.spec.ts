import {expect, test} from '@playwright/test';

import {mockApis} from './support/dossier-mocks';

// The Events and portfolio construction pages were removed: old links land on the dashboard.
test.describe('Removed pages', () => {
  test.beforeEach(async ({page}) => {
    await mockApis(page);
  });

  for (const from of ['/events', '/construction']) {
    test(`${from} redirects to the dashboard`, async ({page}) => {
      await page.goto(from);

      await expect(page).toHaveURL(/\/dashboard$/);
    });
  }
});
