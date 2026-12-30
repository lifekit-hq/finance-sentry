import {expect, test} from '@playwright/test';

import {mockAccounts, WEALTH_SUMMARY_FULL} from './support/accounts-mocks';
import {mockApis} from './support/dossier-mocks';
import {holdGet} from './support/visual-baseline';

// The owner's report: while Accounts loads on a phone, the net-worth card's legend placeholders touch
// one another, where the loaded legend's rows stand apart. Each placeholder row must take a loaded
// row's height, and its bars must stay clear of the next row's by at least that row's padding.
const PHONE = {width: 390, height: 844};

interface RowReading {
  height: number;
  barTop: number;
  barBottom: number;
}

test.use({viewport: PHONE});

test('the loading net-worth card spaces its legend rows as the loaded legend does', async ({
  page,
}) => {
  await mockApis(page);
  await mockAccounts(page);
  const summary = await holdGet(page, 'wealth/summary', WEALTH_SUMMARY_FULL);
  await page.goto('/accounts/list');

  const placeholderRows = page.getByTestId('accounts-skeleton-legend-row');
  await expect(placeholderRows.first()).toBeVisible();
  const placeholders = await placeholderRows.evaluateAll((rows): RowReading[] =>
    rows.map(row => {
      const bars = [...row.querySelectorAll('.cmn-skeleton-sweep')].map(bar =>
        bar.getBoundingClientRect()
      );
      return {
        height: row.getBoundingClientRect().height,
        barTop: Math.min(...bars.map(bar => bar.top)),
        barBottom: Math.max(...bars.map(bar => bar.bottom)),
      };
    })
  );

  summary.release();
  await expect(page.getByTestId('accounts-skeleton')).toHaveCount(0);
  const loadedRow = page.getByTestId('accounts-allocation').locator('li > *').first();
  const loaded = await loadedRow.evaluate(row => {
    const style = getComputedStyle(row);
    return {
      height: row.getBoundingClientRect().height,
      padding: parseFloat(style.paddingTop) + parseFloat(style.paddingBottom),
    };
  });

  expect(placeholders.length).toBeGreaterThan(1);
  for (const [index, row] of placeholders.entries()) {
    expect(row.height, `placeholder row ${index} height`).toBeCloseTo(loaded.height, 0);
    if (index > 0) {
      const gap = row.barTop - placeholders[index - 1].barBottom;
      expect(gap, `gap above placeholder row ${index}`).toBeGreaterThanOrEqual(loaded.padding);
    }
  }
});
