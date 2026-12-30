import {expect, type Page, test} from '@playwright/test';

import {API, mockApis} from './support/dossier-mocks';

interface Item {
  id: string;
  ticker: string;
  exchange: string | null;
  note: string | null;
  addedAt: string;
}

const LONG_NOTE =
  'Add on a pullback to the 50-day average if US commercial revenue growth holds above 30% for a second quarter, and skip if guidance is cut. '
    .repeat(3)
    .trim();

const PLTR: Item = {
  id: 'w1',
  ticker: 'PLTR',
  exchange: 'NASDAQ',
  note: LONG_NOTE,
  addedAt: '2026-10-14T09:00:00Z',
};

/** Opens a watched name's detail from its row (the pane at this width). */
async function openRow(page: Page, ticker: string): Promise<void> {
  // The row's own button, not the swipe's Remove that sits under it.
  await page
    .getByTestId('watchlist-row')
    .filter({hasText: ticker})
    .getByRole('button')
    .filter({hasText: ticker})
    .click();
  await expect(page.getByTestId('watchlist-detail-ticker')).toHaveText(ticker);
}

async function mockWatchlist(page: Page, initial: Item[]): Promise<{removed: string[]}> {
  const items = [...initial];
  const removed: string[] = [];
  await page.route(`${API}/research/watchlist`, route => {
    const request = route.request();
    if (request.method() === 'GET') {
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(items),
      });
    }
    const body = request.postDataJSON() as {ticker: string; exchange?: string; note?: string};
    if (items.some(i => i.ticker === body.ticker)) {
      return route.fulfill({
        status: 409,
        contentType: 'application/json',
        body: JSON.stringify({errorCode: 'WATCHLIST_ITEM_ALREADY_EXISTS'}),
      });
    }
    const created: Item = {
      id: `w${items.length + 10}`,
      ticker: body.ticker,
      exchange: body.exchange ?? null,
      note: body.note ?? null,
      addedAt: '2026-10-15T09:00:00Z',
    };
    items.push(created);
    return route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify(created),
    });
  });
  await page.route(`${API}/research/watchlist/*`, route => {
    const id = route.request().url().split('/').pop() ?? '';
    removed.push(id);
    items.splice(
      items.findIndex(i => i.id === id),
      1
    );
    return route.fulfill({status: 204});
  });
  return {removed};
}

test.describe('Watchlist', () => {
  test.beforeEach(async ({page}) => {
    await mockApis(page);
  });

  test('leads with the explanation and one action when nothing is watched, the form behind it', async ({
    page,
  }) => {
    await mockWatchlist(page, []);
    await page.goto('/watchlist');
    await expect(page.getByText(/your watchlist is empty/i)).toBeVisible();
    await expect(page.getByTestId('watchlist-form')).toHaveCount(0);
    await expect(page.getByTestId('watchlist-row')).toHaveCount(0);
    await expect(page.getByTestId('watchlist-count')).toHaveCount(0);

    await page.getByRole('button', {name: 'Add a name'}).click();
    await expect(page.getByTestId('watchlist-form')).toBeVisible();
    await expect(page.getByText(/your watchlist is empty/i)).toHaveCount(0);
  });

  test('puts the explanation and its action on the first phone screen', async ({page}) => {
    await page.setViewportSize({width: 390, height: 844});
    await mockWatchlist(page, []);
    await page.goto('/watchlist');
    await expect(page.getByText(/your watchlist is empty/i)).toBeInViewport();
    await expect(page.getByRole('button', {name: 'Add a name'})).toBeInViewport();
  });

  test('asks the phone keyboard for capitals and no autocorrect on a ticker, with Next to move on', async ({
    page,
  }) => {
    await mockWatchlist(page, [PLTR]);
    await page.goto('/watchlist');
    const ticker = page.getByTestId('watchlist-ticker').locator('input');
    await expect(ticker).toHaveAttribute('autocapitalize', 'characters');
    await expect(ticker).toHaveAttribute('autocorrect', 'off');
    await expect(ticker).toHaveAttribute('spellcheck', 'false');
    await expect(ticker).toHaveAttribute('enterkeyhint', 'next');
  });

  // FIS-153 (the FIS-116 concept): a row opens its name in the detail, which carries Remove.
  test('counts the names and offers Remove, named after its ticker, in the detail', async ({
    page,
  }) => {
    await mockWatchlist(page, [PLTR]);
    await page.goto('/watchlist');
    await expect(page.getByTestId('watchlist-list').getByRole('heading')).toHaveText(
      /watching\s*1/i
    );
    await openRow(page, 'PLTR');
    await expect(
      page.getByTestId('watchlist-remove').getByRole('button', {name: 'Remove PLTR'})
    ).toBeVisible();
  });

  // FIS-153 (the FIS-116 concept): one muted fact line under the name, facts kept apart by a gap.
  test("says each name's exchange and the day it was added on its row", async ({page}) => {
    await mockWatchlist(page, [PLTR]);
    await page.goto('/watchlist');
    await expect(
      page.getByTestId('watchlist-row').getByTestId('row-facts').locator('span')
    ).toHaveText(['NASDAQ', 'Added 14 Oct 2026']);
  });

  test('steps the detail to the next name with the arrow keys', async ({page}) => {
    const older: Item = {...PLTR, id: 'w2', ticker: 'MRNA', addedAt: '2026-09-02T09:00:00Z'};
    await mockWatchlist(page, [PLTR, older]);
    await page.goto('/watchlist');
    await openRow(page, 'PLTR');

    await page.keyboard.press('ArrowDown');

    await expect(page.getByTestId('watchlist-detail-ticker')).toHaveText('MRNA');
  });

  test('the swipe tray offers Remove as a button that asks first', async ({page}) => {
    const server = await mockWatchlist(page, [PLTR]);
    await page.goto('/watchlist');

    const tray = page.getByRole('button', {name: 'Remove PLTR'}).first();
    await tray.focus();
    await tray.press('Enter');
    await page.getByRole('dialog').getByRole('button', {name: 'Remove'}).click();

    await expect(page.getByTestId('watchlist-row')).toHaveCount(0);
    expect(server.removed).toHaveLength(1);
  });

  test('shows the full note in the detail and links the ticker to its dossier', async ({page}) => {
    await mockWatchlist(page, [PLTR]);
    await page.goto('/watchlist');
    await expect(page.getByTestId('watchlist-row-note')).toHaveCount(0);
    await openRow(page, 'PLTR');
    await expect(page.getByTestId('watchlist-row-note')).toHaveText(LONG_NOTE);
    const link = page.getByTestId('watchlist-ticker-link');
    await expect(link).toHaveText('Open PLTR');
    await link.click();
    await expect(page).toHaveURL(/\/assets\/PLTR/);
  });

  test('adds an item, refuses a duplicate keeping what was typed, and removes after confirming', async ({
    page,
  }) => {
    const server = await mockWatchlist(page, [PLTR]);
    await page.goto('/watchlist');
    await expect(page.getByTestId('watchlist-row')).toHaveCount(1);

    await page.getByTestId('watchlist-ticker').locator('input').fill('MRNA');
    await page.getByTestId('watchlist-note').locator('textarea').fill('Wait for the Q3 print');
    await page.getByTestId('watchlist-add').click();
    await expect(page.getByTestId('watchlist-row')).toHaveCount(2);
    await openRow(page, 'MRNA');
    await expect(page.getByTestId('watchlist-row-note')).toHaveText('Wait for the Q3 print');

    await page.getByTestId('watchlist-ticker').locator('input').fill('PLTR');
    await page.getByTestId('watchlist-note').locator('textarea').fill('typed note');
    await page.getByTestId('watchlist-add').click();
    await expect(page.getByTestId('watchlist-action-error')).toContainText(
      'already on your watchlist'
    );
    await expect(page.getByTestId('watchlist-row')).toHaveCount(2);
    await expect(page.getByTestId('watchlist-note').locator('textarea')).toHaveValue('typed note');

    await page.getByTestId('watchlist-remove').getByRole('button').click();
    await page.getByRole('dialog').getByRole('button', {name: 'Keep'}).click();
    await expect(page.getByTestId('watchlist-row')).toHaveCount(2);

    await page.getByTestId('watchlist-remove').getByRole('button').click();
    await page.getByRole('dialog').getByRole('button', {name: 'Remove'}).click();
    await expect(page.getByTestId('watchlist-row')).toHaveCount(1);
    expect(server.removed).toHaveLength(1);
  });

  test('does not send a ticker or exchange over the backend column limits', async ({page}) => {
    const requests: string[] = [];
    page.on('request', r => {
      if (r.method() === 'POST' && r.url().includes('/research/watchlist')) {
        requests.push(r.url());
      }
    });
    await mockWatchlist(page, []);
    await page.goto('/watchlist');
    await page.getByRole('button', {name: 'Add a name'}).click();
    await page.getByTestId('watchlist-ticker').locator('input').fill('A'.repeat(21));
    await page.getByTestId('watchlist-add').click();
    await expect(page.getByTestId('watchlist-row')).toHaveCount(0);
    await page.getByTestId('watchlist-ticker').locator('input').fill('PLTR');
    await page.getByTestId('watchlist-exchange').locator('input').fill('B'.repeat(21));
    await page.getByTestId('watchlist-add').click();
    await expect(page.getByTestId('watchlist-row')).toHaveCount(0);
    expect(requests).toHaveLength(0);

    await page.getByTestId('watchlist-exchange').locator('input').fill('NASDAQ');
    await page.getByTestId('watchlist-add').click();
    await expect(page.getByTestId('watchlist-row')).toHaveCount(1);
    expect(requests).toHaveLength(1);
  });
});
