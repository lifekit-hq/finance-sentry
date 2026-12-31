import {expect, type Page, type Request, test} from '@playwright/test';

import {openAlert} from './support/alerts-page';

const API = '**/api/v1';
const PAGE_SIZE = 20;
const TOTAL = 45;

const AUTH_RESPONSE = {
  user: {
    id: 'test-user-id',
    email: 'test@gmail.com',
    roles: ['Owner'],
    permissions: ['connections.manage', 'ai.use', 'ops.admin'],
  },
  expiresAt: '2027-01-01T00:00:00Z',
};

function alertItem(overrides: Record<string, unknown>) {
  return {
    id: 'a',
    type: 'LowBalance',
    severity: 'Info',
    title: 'Title',
    message: '',
    referenceId: null,
    referenceLabel: null,
    isRead: true,
    isResolved: false,
    createdAt: '2026-10-01T09:00:00Z',
    resolvedAt: null,
    occurrenceCount: 1,
    lastOccurredAt: '2026-10-01T09:00:00Z',
    ...overrides,
  };
}

function pageOf(pageNumber: number, pageSize: number, items: unknown[]) {
  return {
    items,
    totalCount: TOTAL,
    unreadCount: 3,
    page: pageNumber,
    pageSize,
    totalPages: Math.ceil(TOTAL / pageSize),
  };
}

const FIRST_PAGE_ITEMS = [
  alertItem({
    id: 'open-1',
    type: 'DuplicateCharge',
    title: 'Possible duplicate charge',
    severity: 'Warning',
    isRead: false,
    occurrenceCount: 7,
  }),
  alertItem({
    id: 'resolved-1',
    type: 'LowBalance',
    title: 'Low balance on Revolut',
    severity: 'Error',
    isResolved: true,
    resolvedAt: '2026-10-02T09:00:00Z',
  }),
  alertItem({
    id: 'asset-1',
    type: 'EarningsAhead',
    title: 'AAPL reports earnings soon',
    referenceLabel: 'AAPL',
  }),
  alertItem({
    id: 'budget-1',
    type: 'BudgetBreach',
    severity: 'Warning',
    title: 'Groceries budget exceeded, and the month still has nine days left to run',
  }),
  alertItem({id: 'job-1', type: 'JobFailure', severity: 'Error', title: 'A background job failed'}),
];

// A full first page: the list asks for the next page by the rows it holds, as the server fills a
// page before it starts the next one.
const FILLER_ITEMS = Array.from({length: PAGE_SIZE - FIRST_PAGE_ITEMS.length}, (_, i) =>
  alertItem({id: `filler-${i}`, title: `Older alert ${i}`})
);

const SECOND_PAGE_ITEMS = [
  alertItem({id: 'p2-1', type: 'PriceHike', title: 'Streaming price hike'}),
];

async function mockApis(page: Page): Promise<Request[]> {
  const listRequests: Request[] = [];
  const json = (body: unknown) => ({contentType: 'application/json', body: JSON.stringify(body)});
  await page.route(`${API}/auth/me`, route => route.fulfill(json(AUTH_RESPONSE)));
  await page.route(`${API}/auth/refresh`, route => route.fulfill(json(AUTH_RESPONSE)));
  await page.route(`${API}/alerts/unread-count`, route => route.fulfill(json({count: 3})));
  await page.route(`${API}/alerts/*/read`, route => route.fulfill({status: 204}));
  await page.route(`${API}/alerts?**`, route => {
    const request = route.request();
    listRequests.push(request);
    const url = new URL(request.url());
    const pageNumber = Number(url.searchParams.get('page'));
    const pageSize = Number(url.searchParams.get('pageSize'));
    const items = pageNumber === 1 ? [...FIRST_PAGE_ITEMS, ...FILLER_ITEMS] : SECOND_PAGE_ITEMS;
    return route.fulfill(json(pageOf(pageNumber, pageSize, items)));
  });
  await page.route(`${API}/accounts**`, route => route.fulfill(json([])));
  await page.route(`${API}/budgets**`, route => route.fulfill(json([])));
  await page.route(`${API}/transactions**`, route =>
    route.fulfill(json({items: [], totalCount: 0}))
  );
  return listRequests;
}

test.describe('Alerts page', () => {
  let listRequests: Request[];

  test.beforeEach(async ({page}) => {
    listRequests = await mockApis(page);
  });

  test('loads the next page as the end of the list comes into reach', async ({page}) => {
    await page.goto('/alerts');
    await expect(page.getByText('Possible duplicate charge')).toBeVisible();
    await expect(page.getByTestId('alerts-pager')).toHaveCount(0);
    expect(new URL(listRequests[0].url()).searchParams.get('pageSize')).toBe(String(PAGE_SIZE));

    await page.getByTestId('alert-row').last().scrollIntoViewIfNeeded();

    await expect(page.getByText('Streaming price hike')).toBeVisible();
    await expect(page.getByText('Possible duplicate charge')).toBeVisible();
    expect(listRequests.some(r => new URL(r.url()).searchParams.get('page') === '2')).toBe(true);
  });

  test('groups alerts into Needs you and For your information, by group and icon only', async ({
    page,
  }) => {
    await page.goto('/alerts');

    const needsYou = page.getByTestId('alerts-needs-you');
    const information = page.getByTestId('alerts-information');
    await expect(needsYou.getByTestId('alert-row')).toHaveCount(3);
    await expect(needsYou).toContainText('Possible duplicate charge');
    await expect(needsYou).toContainText('A background job failed');
    await expect(information).toContainText('Low balance on Revolut');
    await expect(information).toContainText('AAPL reports earnings soon');
    await expect(page.locator('cmn-alert-item')).toHaveCount(0);
    await expect(page.getByTestId('alerts-subtitle')).toHaveText('3 unread alerts need you');
  });

  test('lets a long title wrap to a second line instead of cutting it off', async ({page}) => {
    await page.goto('/alerts');

    const title = page
      .getByTestId('alert-title')
      .filter({hasText: 'Groceries budget exceeded, and the month'});
    await expect(title).toBeVisible();
    const box = await title.boundingBox();
    const lineHeight = await title.evaluate(el => parseFloat(getComputedStyle(el).lineHeight));
    expect(box?.height).toBeGreaterThan(lineHeight * 1.5);
  });

  test('says Resolved on a resolved alert and keeps its text at full strength', async ({page}) => {
    await page.goto('/alerts');

    const resolved = page.locator('[data-resolved="true"]');
    await expect(resolved).toHaveCount(1);
    await expect(resolved).toContainText('Low balance on Revolut');
    await expect(resolved.getByTestId('alert-resolved')).toHaveText('Resolved');
    await expect(resolved.getByTestId('alert-title')).toHaveCSS('opacity', '1');
  });

  test('opens the alert in a detail with its one action, and the action goes where it says', async ({
    page,
  }) => {
    await page.goto('/alerts');
    await openAlert(page, 'Possible duplicate charge');

    const detail = page.getByTestId('alert-detail');
    await expect(detail).toContainText('Needs you');
    await expect(detail).toContainText('×7');
    await detail.getByRole('button', {name: 'See transactions'}).click();
    // The ledger opens on This month, as it does from the tab.
    await expect(page).toHaveURL(/\/transactions\?from=\d{4}-\d{2}-01&to=\d{4}-\d{2}-\d{2}$/);
  });

  test('routes an asset alert to its dossier from the detail', async ({page}) => {
    await page.goto('/alerts');
    await openAlert(page, 'AAPL reports earnings soon');
    await page.getByTestId('alert-detail').getByRole('button', {name: 'Open AAPL'}).click();
    await expect(page).toHaveURL(/\/assets\/AAPL$/);
  });

  test('an alert with no destination offers only Dismiss', async ({page}) => {
    await page.goto('/alerts');
    await openAlert(page, 'A background job failed');

    const detail = page.getByTestId('alert-detail');
    await expect(detail.getByRole('button', {name: 'Dismiss'})).toBeVisible();
    await expect(detail.getByTestId('alert-detail-action')).toHaveCount(0);
    await expect(page).toHaveURL(/\/alerts$/);
  });

  test('Dismiss hides the alert at once, Undo brings it back and no delete is sent', async ({
    page,
  }) => {
    const deleted: string[] = [];
    await page.route(`${API}/alerts/job-1`, route => {
      deleted.push(route.request().url());
      return route.fulfill({status: 204});
    });
    await page.goto('/alerts');
    await openAlert(page, 'A background job failed');
    await page.getByTestId('alert-detail').getByRole('button', {name: 'Dismiss'}).click();

    await expect(page.getByText('A background job failed')).toHaveCount(0);
    await page.getByRole('button', {name: 'Undo'}).click();

    await expect(page.getByTestId('alerts-needs-you')).toContainText('A background job failed');
    expect(deleted).toHaveLength(0);
  });

  test('a dismissal not undone is sent when the app is hidden', async ({page}) => {
    const deleted: string[] = [];
    await page.route(`${API}/alerts/job-1`, route => {
      deleted.push(route.request().url());
      return route.fulfill({status: 204});
    });
    await page.goto('/alerts');
    await openAlert(page, 'A background job failed');
    await page.getByTestId('alert-detail').getByRole('button', {name: 'Dismiss'}).click();
    expect(deleted).toHaveLength(0);

    await page.evaluate(() => {
      Object.defineProperty(document, 'visibilityState', {configurable: true, get: () => 'hidden'});
      document.dispatchEvent(new Event('visibilitychange'));
    });

    await expect.poll(() => deleted.length).toBe(1);
  });

  // The swipe tray is a real button, so a keyboard user dismisses without a swipe.
  test("a keyboard user dismisses from the row's swipe tray", async ({page}) => {
    await page.goto('/alerts');

    const tray = page.getByRole('button', {
      name: /Dismiss A background job failed/,
      includeHidden: true,
    });
    await tray.focus();
    await tray.press('Enter');

    await expect(page.getByText('A background job failed')).toHaveCount(0);
    await expect(page.getByRole('button', {name: 'Undo'})).toBeVisible();
  });

  // FIS-124: in the PC pane, ArrowDown in the list moves the detail to the next alert.
  test('ArrowDown in the list moves the detail pane to the next alert', async ({page}) => {
    await page.setViewportSize({width: 1440, height: 900});
    await page.goto('/alerts');
    await openAlert(page, 'Possible duplicate charge');
    const detail = page.getByTestId('alert-detail');
    await expect(detail.getByTestId('alert-detail-title')).toHaveText('Possible duplicate charge');

    await page.keyboard.press('ArrowDown');

    await expect(detail.getByTestId('alert-detail-title')).toHaveText(
      /^\s*Groceries budget exceeded/
    );
  });

  // FIS-208: on a PC an empty inbox is a plain list, with no pane asking to choose an alert.
  test('an empty inbox on a PC shows only the empty list, with no detail pane', async ({page}) => {
    await page.route(`${API}/alerts/unread-count`, route =>
      route.fulfill({contentType: 'application/json', body: JSON.stringify({count: 0})})
    );
    await page.route(`${API}/alerts?**`, route =>
      route.fulfill({
        contentType: 'application/json',
        body: JSON.stringify({
          items: [],
          totalCount: 0,
          unreadCount: 0,
          page: 1,
          pageSize: PAGE_SIZE,
          totalPages: 0,
        }),
      })
    );
    await page.setViewportSize({width: 1440, height: 900});
    await page.goto('/alerts');

    await expect(page.getByText('All your accounts are healthy.')).toBeVisible();
    await expect(page.getByRole('region', {name: 'Alert', exact: true})).toHaveCount(0);
    await expect(page.getByTestId('alerts-pane-empty')).toHaveCount(0);
  });

  test('Mark all read in the page actions reads every alert', async ({page}) => {
    const read: string[] = [];
    await page.route(`${API}/alerts/read-all`, route => {
      read.push(route.request().method());
      return route.fulfill({status: 204});
    });
    await page.goto('/alerts');

    await page.getByRole('button', {name: 'Mark all read'}).click();

    await expect.poll(() => read).toEqual(['PATCH']);
  });
});
