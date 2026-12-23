import {expect, type Page, test} from '@playwright/test';

import {INSTITUTION_ROW} from './support/accounts-mocks';
import {
  API,
  AUTH_RESPONSE,
  DOSSIER_AAPL,
  DOSSIER_UNKNOWN,
  EMPTY_LEDGER_READ,
  LEDGER_READ_NARRATIVE,
  mockApis,
} from './support/dossier-mocks';
import {holdGet} from './support/visual-baseline';

// The facts grid: a tile is a button named by its label and headline; its panel draws only while it is open.
const facts = (page: Page) => page.getByTestId('dossier-facts');
const tile = (page: Page, label: string) =>
  facts(page).getByRole('button', {name: new RegExp(`^${label}`)});
const openTile = async (page: Page, label: string): Promise<void> => {
  await tile(page, label).click();
  await expect(tile(page, label)).toHaveAttribute('aria-expanded', 'true');
};

test.describe('Asset Dossier', () => {
  test.beforeEach(async ({page}) => {
    await mockApis(page);
  });

  test('click holding symbol navigates to dossier page', async ({page}) => {
    await page.goto('/accounts/list');
    const broker = page.locator(INSTITUTION_ROW, {hasText: 'Interactive Brokers'});
    await broker.locator('button[aria-controls]').first().click();
    // The whole position row is the click target
    await broker.getByTestId('position-row').filter({hasText: 'AAPL'}).click();

    // Should land on the dossier URL
    await expect(page).toHaveURL(/\/assets\/AAPL/);
  });

  test('dossier page renders symbol header', async ({page}) => {
    await page.goto('/assets/AAPL');
    await expect(page.getByRole('heading', {name: 'AAPL', level: 1})).toBeVisible();
  });

  test('dossier opens on the verdict, with the price and the day change opposite', async ({
    page,
  }) => {
    await page.goto('/assets/AAPL');
    const header = page.getByTestId('dossier-verdict-header');
    await expect(header).toContainText('Avoid');
    await expect(header).toContainText('For new money');
    await expect(header).toContainText('Thesis active');
    await expect(header).toContainText('You hold this.');
    await expect(header).toContainText('$189.30');
    await expect(header).toContainText('+1.23%');
    await expect(header).toContainText('+$2.30');
    // The price moved out of the hero with it.
    await expect(page.getByTestId('dossier-price')).toHaveCount(0);
  });

  test('dossier without a scorecard keeps the price and the day change in the hero', async ({
    page,
  }) => {
    await page.route(`${API}/research/assets/AAPL/dossier`, route =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({...DOSSIER_AAPL, scorecard: null}),
      })
    );
    await page.goto('/assets/AAPL');
    await expect(page.getByTestId('dossier-verdict-header')).toHaveCount(0);
    await expect(page.getByTestId('dossier-price')).toHaveText('$189.30');
    await expect(page.getByTestId('dossier-day-change')).toHaveText('+1.23%');
  });

  test('dossier header keeps its slot when there is no quote', async ({page}) => {
    await page.goto('/assets/ZZZZ');
    await expect(page.getByRole('heading', {name: 'ZZZZ', level: 1})).toBeVisible();
    await expect(page.getByTestId('dossier-price')).toHaveCount(0);
    const slot = await page.getByTestId('dossier-quote').boundingBox();
    expect(slot?.height).toBeGreaterThanOrEqual(48);
  });

  test('dossier header never quotes a crypto holding by its bare ticker', async ({page}) => {
    const btcDossier = {
      ...DOSSIER_UNKNOWN,
      symbol: 'BTC',
      performance: null,
      position: {
        provider: 'binance',
        assetClass: 'Crypto',
        quantity: 0.5,
        currentValueUsd: 30000,
        costBasisUsd: null,
        unrealizedPnlUsd: null,
        unrealizedPnlPercent: null,
        shareOfBookPercent: null,
        taxLots: [],
      },
    };
    await page.route(`${API}/research/assets/BTC/dossier`, route =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(btcDossier),
      })
    );
    const quoteRequests: string[] = [];
    page.on('request', req => {
      if (req.url().includes('/research/quotes')) {
        quoteRequests.push(req.url());
      }
    });

    await page.goto('/assets/BTC');
    await expect(page.getByRole('heading', {name: 'BTC', level: 1})).toBeVisible();
    await expect(page.getByTestId('dossier-quote')).toBeVisible();
    await page.waitForLoadState('networkidle');
    await expect(page.getByTestId('dossier-price')).toHaveCount(0);
    expect(quoteRequests).toEqual([]);
  });

  test('dossier hero opens with the company, quote slot and position strip', async ({page}) => {
    await page.goto('/assets/AAPL');
    const hero = page.getByTestId('dossier-hero');
    await expect(hero.getByTestId('dossier-name')).toHaveText('Apple Inc.');
    await expect(hero.getByTestId('dossier-profile')).toContainText(
      'AAPL · Technology · Consumer Electronics'
    );
    const strip = hero.getByTestId('position-strip');
    await expect(strip.getByTestId('position-value')).toContainText('$17,500.00');
    await expect(strip.getByTestId('position-pnl')).toContainText('$2,500.00');
    await expect(strip.getByTestId('position-pnl')).toContainText('16.67%');
    await expect(strip.getByTestId('position-share')).toContainText('12.5%');
    await expect(strip.getByTestId('position-provider-link')).toBeVisible();
  });

  test('section chips open their tile and land on the grid', async ({page}) => {
    await page.goto('/assets/AAPL');
    const chips = page.getByTestId('dossier-chips');
    await expect(chips).toBeVisible();

    await chips.getByRole('button', {name: 'News'}).click();

    await expect(tile(page, 'News')).toHaveAttribute('aria-expanded', 'true');
    await expect(facts(page)).toBeInViewport();
    await expect(page.getByText('Apple reports record services revenue in Q3')).toBeVisible();
  });

  test('the facts are a grid of one-line tiles: three across on a desktop, two on a phone', async ({
    page,
  }) => {
    await page.setViewportSize({width: 1280, height: 900});
    await page.goto('/assets/AAPL');
    const tiles = facts(page).getByRole('button');
    await expect(tiles.first()).toBeVisible();
    const rows = async (): Promise<number> =>
      new Set(
        await tiles.evaluateAll(els => els.map(el => Math.round(el.getBoundingClientRect().top)))
      ).size;
    const count = await tiles.count();

    expect(await rows()).toBe(Math.ceil(count / 3));

    await page.setViewportSize({width: 390, height: 900});
    await expect.poll(rows).toBe(Math.ceil(count / 2));
  });

  test('one panel is shared: opening a tile closes the one before it, and a tile can be shut', async ({
    page,
  }) => {
    await page.goto('/assets/AAPL');
    await openTile(page, 'Analysts');
    await expect(page.getByTestId('recommendation-verdict')).toBeVisible();

    await openTile(page, 'News');

    await expect(tile(page, 'Analysts')).toHaveAttribute('aria-expanded', 'false');
    await expect(page.getByTestId('recommendation-verdict')).toHaveCount(0);
    await expect(facts(page).getByRole('region')).toHaveCount(1);

    await page.keyboard.press('Escape');
    await expect(facts(page).getByRole('region')).toHaveCount(0);
  });

  test('an alert fragment opens the tile its card had', async ({page}) => {
    // Held until the skeleton shows, as on a slow load: cmn-async-state then keeps the loaded dossier out of the
    // page for the skeleton's minimum display, and the fragment must still land on the grid.
    const dossier = await holdGet(page, 'research/assets/AAPL/dossier', DOSSIER_AAPL);
    await page.goto('/assets/AAPL#analyst-coverage');
    await expect(page.getByTestId('dossier-skeleton')).toBeVisible();
    dossier.release();

    await expect(tile(page, 'Analysts')).toHaveAttribute('aria-expanded', 'true');
    await expect(page.getByTestId('recommendation-verdict')).toBeVisible();
    await expect(facts(page)).toBeInViewport();
  });

  test('why it moved is a tile per day, with the size of the move and its causes', async ({
    page,
  }) => {
    await page.goto('/assets/AAPL');
    await expect(tile(page, 'Moved 15 Aug')).toContainText('+6.4% · news, signal');
    await expect(tile(page, 'Moved 6 Aug')).toContainText('-5.3% · no cause found');

    await openTile(page, 'Moved 15 Aug');
    const move = page.getByTestId('notable-move');
    await expect(page.getByTestId('move-summary')).toContainText('+6.4%');
    await expect(page.getByTestId('move-cause-news')).toContainText('1 news');
    await expect(page.getByTestId('move-cause-signal')).toContainText('1 signal');
    await expect(move.getByRole('link', {name: /record services revenue/})).toBeVisible();

    await openTile(page, 'Moved 6 Aug');
    await expect(page.getByTestId('notable-move')).toContainText('no linked news or signal found');
  });

  test('dossier page writes enums in words and renders yield and peers', async ({page}) => {
    await page.goto('/assets/AAPL');
    await openTile(page, 'Analysts');
    await expect(page.getByText('Target changed')).toBeVisible();
    await openTile(page, 'News');
    await expect(facts(page).getByText('Yahoo Finance')).toBeVisible();
    await expect(page.getByText('yahoo:AAPL')).toHaveCount(0);
    await openTile(page, 'Valuation');
    const dividend = page.getByTestId('fundamental-dividend-yield');
    await expect(dividend).toContainText('Dividend yield');
    await expect(dividend).toContainText('0.50%');
    await expect(page.getByTestId('valuation-peers')).toContainText('Versus Technology peers');
    await expect(page.getByTestId('valuation-peer')).toHaveCount(2);
  });

  test('dossier page renders thesis section', async ({page}) => {
    await page.goto('/assets/AAPL');
    await expect(tile(page, 'Plan')).toContainText('Active');
    await openTile(page, 'Plan');
    await expect(page.getByText('Apple continues to expand its services revenue')).toBeVisible();
  });

  test('dossier page renders analyst coverage', async ({page}) => {
    await page.goto('/assets/AAPL');
    await openTile(page, 'Analysts');
    await expect(page.getByText('Goldman Sachs')).toBeVisible();
  });

  test('dossier page renders recent news', async ({page}) => {
    await page.goto('/assets/AAPL');
    await expect(tile(page, 'News')).toContainText('2 articles');
    await openTile(page, 'News');
    await expect(page.getByText('Apple reports record services revenue in Q3')).toBeVisible();
  });

  test('the top bar back chevron returns to accounts', async ({page}) => {
    await page.goto('/assets/AAPL');
    await expect(page.getByRole('heading', {name: 'AAPL', level: 1})).toBeVisible();

    await page.getByRole('button', {name: 'Back'}).click();

    await expect(page).toHaveURL(/\/accounts/);
  });

  test("the dossier's provider link opens that institution's accordion on Accounts", async ({
    page,
  }) => {
    await page.goto('/assets/AAPL');

    await page.getByTestId('position-provider-link').click();

    await expect(page).toHaveURL(/\/accounts\/list\?provider=ibkr/);
    const broker = page.locator(INSTITUTION_ROW, {hasText: 'Interactive Brokers'});
    await expect(broker.locator('button[aria-controls]').first()).toHaveAttribute(
      'aria-expanded',
      'true'
    );
    await expect(broker.getByTestId('position-row').first()).toBeVisible();
    await expect(broker.getByTestId('institution-investments-link')).toHaveCount(0);
  });

  test('accounts list position row opens the asset dossier', async ({page}) => {
    await page.goto('/accounts/list');
    const broker = page.locator(INSTITUTION_ROW, {hasText: 'Interactive Brokers'});
    await broker.locator('button[aria-controls]').first().click();

    await broker.getByTestId('position-row').first().click();

    await expect(page).toHaveURL(/\/assets\//);
  });

  test('dossier page keeps tax lots collapsed and shows triggers as sentences', async ({page}) => {
    await page.goto('/assets/AAPL');
    const lots = page.getByTestId('tax-lots');
    await expect(lots).toBeVisible();
    await expect(lots).not.toHaveAttribute('open', '');
    await expect(lots.locator('summary')).toContainText('Tax lots (');
    // The verdict block's kill-switch lists the same rule, so look in the thesis panel.
    await openTile(page, 'Plan');
    await expect(
      page.getByTestId('thesis').getByText('Revenue growth (YoY) falls below 5.0%')
    ).toBeVisible();
  });

  test('dossier page renders the recommendation trend as one verdict and bar', async ({page}) => {
    await page.goto('/assets/AAPL');
    await openTile(page, 'Analysts');
    await expect(page.getByText('Recommendation Trend')).toBeVisible();
    await expect(page.getByTestId('recommendation-verdict')).toContainText(
      '30 of 36 analysts rate it Buy'
    );
    await expect(page.getByTestId('recommendation-bar')).toBeVisible();
    await expect(page.getByTestId('trend-list')).toContainText('Strong buy');
    await expect(page.getByTestId('trend-list')).toContainText('18');
  });

  test('dossier page renders the radar trend sparkline for multiple signals', async ({page}) => {
    await page.goto('/assets/AAPL');
    await expect(tile(page, 'Signals')).toContainText('3 signals');
    await openTile(page, 'Signals');
    // The sparkline is rendered when there are >= 2 signals
    await expect(page.locator('cmn-line-chart canvas')).toBeVisible();
    // Latest reading is shown in the header
    await expect(page.getByText('Latest')).toBeVisible();
  });

  test('a symbol with no data on file renders a no-data state, not empty sections', async ({
    page,
  }) => {
    await page.goto('/assets/ZZZZ');

    await expect(page.getByRole('heading', {name: 'ZZZZ', level: 1})).toBeVisible();
    await expect(page.getByTestId('dossier-no-data')).toContainText('Nothing on file for ZZZZ');
    // No section card is rendered at all — not even a hollow one.
    await expect(page.getByText('Position', {exact: true})).toHaveCount(0);
    await expect(page.getByTestId('dossier-facts')).toHaveCount(0);
    await expect(page.getByTestId('ledger-read-card')).toHaveCount(0);
  });
});

test.describe('Asset Dossier - chart, checks and returns', () => {
  test.beforeEach(async ({page}) => {
    await mockApis(page);
  });

  test('hero carries the thesis hook, the performance strip and the size against the cap', async ({
    page,
  }) => {
    await page.goto('/assets/AAPL');
    const hero = page.getByTestId('dossier-hero');
    await expect(hero.getByTestId('dossier-hook')).toContainText('12.5% of book');
    await expect(hero.getByTestId('performance-strip')).toContainText('+22.2%');
    await expect(hero.getByTestId('performance-strip')).toContainText('from 52w high');
    await expect(hero.getByTestId('size-cap-text')).toContainText('10');
    await expect(hero.getByTestId('size-cap-mark')).toBeVisible();
  });

  test('checks sit next to the wheel and open to their rules and values', async ({page}) => {
    await page.goto('/assets/AAPL');
    const checks = page.getByTestId('dossier-checks');
    await expect(checks.getByTestId('checks-wheel')).toBeVisible();
    await expect(checks).toContainText('6 of 10 pass');
    const value = checks.getByTestId('check-axis-value');
    await value.locator('summary').click();
    await expect(value).toContainText('P/E below its own 5-year average');
    await expect(value).toContainText('28.5x vs 25.3x');
    await expect(value).toContainText('median of 2 peers');
  });

  test('price block reads the whole history: S&P 500 overlay, period tabs and the average cost', async ({
    page,
  }) => {
    const request = page.waitForRequest(req => req.url().includes('/chart?range=MAX'));
    await page.goto('/assets/AAPL');
    await request;
    const chart = page.getByTestId('price-chart');
    await expect(chart.locator('canvas')).toBeVisible();
    await expect(chart.getByTestId('chart-trade')).toHaveCount(3);
    await expect(chart.getByRole('tab', {name: '1Y'})).toHaveAttribute('aria-selected', 'true');
    await expect(chart.getByTestId('chart-key')).toContainText('Your average cost $150.00');

    // A period is the block's own cut of the history already loaded: no second request.
    await chart.getByRole('tab', {name: '5Y'}).click();
    await expect(chart.getByRole('tab', {name: '5Y'})).toHaveAttribute('aria-selected', 'true');
  });

  test('return decomposition splits unrealized, realized, dividends and currency', async ({
    page,
  }) => {
    await page.goto('/assets/AAPL');
    const returns = page.getByTestId('returns');
    await expect(returns.getByTestId('returns-total')).toContainText('$3,067');
    await expect(returns.getByTestId('returns-realized')).toContainText('$519');
    await expect(returns.getByTestId('returns-dividends')).toContainText('$48');
    await expect(returns.getByTestId('returns-currency')).toContainText('Not available');
  });

  test('"Is it cheap?" names the analyst source and saves a target of your own', async ({page}) => {
    await page.goto('/assets/AAPL');
    await openTile(page, 'Valuation');
    const valuation = page.getByTestId('valuation');
    await expect(valuation.getByTestId('target-range')).toBeVisible();
    await expect(valuation.getByTestId('target-source')).toContainText('36 analysts');
    await expect(valuation.getByTestId('target-marker-mine')).toHaveCount(0);

    await valuation.getByTestId('my-target-edit').getByRole('button').click();
    await valuation.getByTestId('my-target-input').locator('input').fill('230');
    const saved = page.waitForRequest(
      req => req.url().endsWith('/research/assets/AAPL/target') && req.method() === 'PUT'
    );
    await valuation.getByTestId('my-target-save').getByRole('button').click();
    expect((await saved).postDataJSON()).toEqual({targetPrice: 230, currency: 'USD'});

    await expect(valuation.getByTestId('my-target-value')).toHaveText('$230.00');
    await expect(valuation.getByTestId('target-marker-mine')).toBeVisible();

    await valuation.getByTestId('my-target-clear').getByRole('button').click();
    await expect(valuation.getByTestId('my-target-value')).toHaveCount(0);
  });

  test('ownership is marked not available and the data status names each source', async ({
    page,
  }) => {
    await page.goto('/assets/AAPL');
    await openTile(page, 'Ownership');
    await expect(page.getByTestId('ownership')).toContainText('Not available');
    await expect(page.getByTestId('data-status-chart')).toContainText('Yahoo Finance');
    await expect(page.getByTestId('data-status-returns')).toContainText('3 fills');
  });

  test('a crypto holding keeps the price and your own target on the band, with analysts, fundamentals, peers and ownership hidden', async ({
    page,
  }) => {
    await page.goto('/assets/BTC');
    await expect(page.getByRole('heading', {name: 'BTC', level: 1})).toBeVisible();
    await expect(page.getByTestId('price-chart').locator('canvas')).toBeVisible();
    await expect(page.getByTestId('check-axis-momentum')).toBeVisible();
    await expect(page.getByTestId('dossier-checks')).toContainText('3 of 4 pass');
    await expect(page.getByTestId('check-axis-value')).toHaveCount(0);
    await expect(page.getByTestId('checks-wheel')).toHaveCount(0);
    await openTile(page, 'Price & target');
    await expect(page.getByTestId('valuation')).toContainText('Price & your target');
    await expect(page.getByTestId('target-band')).toBeVisible();
    await expect(page.getByTestId('my-target')).toBeVisible();
    await expect(page.getByTestId('target-marker-analyst')).toHaveCount(0);
    await expect(page.getByTestId('target-source')).toHaveCount(0);
    await expect(page.getByTestId('fundamentals')).toHaveCount(0);
    await expect(page.getByTestId('valuation-peers')).toHaveCount(0);
    await expect(page.getByTestId('recommendation-verdict')).toHaveCount(0);
    await expect(tile(page, 'Ownership')).toHaveCount(0);
    await expect(tile(page, 'Analysts')).toHaveCount(0);
  });
});

test.describe("Ledger's read", () => {
  test.beforeEach(async ({page}) => {
    await mockApis(page);
  });

  test('offers to generate when nothing is cached', async ({page}) => {
    await page.goto('/assets/AAPL');

    // Nothing generated: a single line with the action, not a card.
    await expect(page.getByTestId('ledger-read-card')).toHaveCount(0);
    await expect(page.getByTestId('ledger-read-empty')).toBeVisible();
    await expect(page.getByTestId('ledger-read-generate')).toBeVisible();
    await expect(page.getByTestId('ledger-read-narrative')).toHaveCount(0);
    // The API reports a missing cache as stale — nothing was ever generated, so no flag.
    await expect(page.getByTestId('ledger-read-stale')).toHaveCount(0);
  });

  test('generate button posts to the agent and renders the returned read', async ({page}) => {
    let postCount = 0;
    await page.route(`${API}/research/assets/AAPL/narrative**`, route => {
      if (route.request().method() === 'POST') {
        postCount += 1;
        return route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            symbol: 'AAPL',
            narrative: LEDGER_READ_NARRATIVE,
            generatedAt: '2026-09-03T09:00:00Z',
            isStale: false,
            cached: false,
          }),
        });
      }
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(EMPTY_LEDGER_READ),
      });
    });

    await page.goto('/assets/AAPL');
    await page.getByTestId('ledger-read-generate').click();

    await expect(page.getByTestId('ledger-read-narrative')).toContainText(LEDGER_READ_NARRATIVE);
    await expect(page.getByTestId('ledger-read-regenerate')).toBeVisible();
    expect(postCount).toBe(1);
  });

  test('a cached read renders on load without regenerating', async ({page}) => {
    let postCount = 0;
    await page.route(`${API}/research/assets/AAPL/narrative**`, route => {
      if (route.request().method() === 'POST') {
        postCount += 1;
      }
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          symbol: 'AAPL',
          narrative: LEDGER_READ_NARRATIVE,
          generatedAt: '2026-09-03T09:00:00Z',
          isStale: false,
          cached: true,
        }),
      });
    });

    await page.goto('/assets/AAPL');

    await expect(page.getByTestId('ledger-read-narrative')).toContainText(LEDGER_READ_NARRATIVE);
    await expect(page.getByTestId('ledger-read-generated')).toBeVisible();
    await expect(page.getByTestId('ledger-read-stale')).toHaveCount(0);
    expect(postCount).toBe(0);
  });

  test('a stale cached read still renders, flagged out of date', async ({page}) => {
    await page.route(`${API}/research/assets/AAPL/narrative**`, route =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          symbol: 'AAPL',
          narrative: LEDGER_READ_NARRATIVE,
          generatedAt: '2026-08-01T09:00:00Z',
          isStale: true,
          cached: true,
        }),
      })
    );

    await page.goto('/assets/AAPL');

    await expect(page.getByTestId('ledger-read-narrative')).toContainText(LEDGER_READ_NARRATIVE);
    await expect(page.getByTestId('ledger-read-stale')).toBeVisible();
    await expect(page.getByTestId('ledger-read-regenerate')).toBeVisible();
  });

  test('surfaces a friendly message when the agent is unavailable', async ({page}) => {
    await page.route(`${API}/research/assets/AAPL/narrative**`, route => {
      if (route.request().method() === 'POST') {
        return route.fulfill({
          status: 503,
          contentType: 'application/json',
          body: JSON.stringify({
            error: 'Ledger could not produce a read right now. Try again shortly.',
            errorCode: 'LEDGER_READ_UNAVAILABLE',
          }),
        });
      }
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(EMPTY_LEDGER_READ),
      });
    });

    await page.goto('/assets/AAPL');
    await page.getByTestId('ledger-read-generate').click();

    await expect(page.getByTestId('ledger-read-error')).toContainText(
      'Ledger could not produce a read right now.'
    );
  });
});

test.describe('AI surfaces gated by the ai.use permission', () => {
  const NON_OWNER_AUTH = {
    ...AUTH_RESPONSE,
    user: {...AUTH_RESPONSE.user, roles: ['Member'], permissions: ['connections.manage']},
  };

  async function signInAsMember(page: Page): Promise<void> {
    for (const endpoint of ['auth/me', 'auth/refresh']) {
      await page.route(`${API}/${endpoint}`, route =>
        route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify(NON_OWNER_AUTH),
        })
      );
    }
  }

  test.beforeEach(async ({page}) => {
    await mockApis(page);
  });

  test('a Member without ai.use sees no Ledger read block and never requests it', async ({
    page,
  }) => {
    await signInAsMember(page);
    const narrativeRequests: string[] = [];
    page.on('request', req => {
      if (req.url().includes('/narrative')) {
        narrativeRequests.push(req.method());
      }
    });

    await page.goto('/assets/AAPL');

    await expect(page.getByRole('heading', {name: 'AAPL', level: 1})).toBeVisible();
    await expect(page.getByTestId('ledger-read-unavailable')).toHaveCount(0);
    await expect(page.getByTestId('ledger-read-empty')).toHaveCount(0);
    await expect(page.getByTestId('ledger-read-card')).toHaveCount(0);
    await expect(page.getByTestId('ledger-read-generate')).toHaveCount(0);
    expect(narrativeRequests).toEqual([]);
  });

  test('a Member without ai.use gets no chat widget, no Ledger nav item, and /ledger redirects', async ({
    page,
  }) => {
    await signInAsMember(page);

    await page.goto('/assets/AAPL');
    await expect(page.getByRole('heading', {name: 'AAPL', level: 1})).toBeVisible();
    await expect(page.locator('fns-chat-widget')).toHaveCount(0);
    await expect(
      page.getByRole('navigation').getByRole('button', {name: 'Ledger', exact: true})
    ).toHaveCount(0);

    await page.goto('/ledger');
    await expect(page).toHaveURL(/\/dashboard/);
  });

  test('the owner keeps the chat widget, the Ledger nav item and the generate button', async ({
    page,
  }) => {
    await page.goto('/assets/AAPL');

    await expect(page.getByTestId('ledger-read-generate')).toBeVisible();
    await expect(page.getByTestId('ledger-read-unavailable')).toHaveCount(0);
    await expect(page.locator('fns-chat-widget')).toHaveCount(1);
    await expect(
      page.getByRole('navigation').getByRole('button', {name: 'Ledger', exact: true})
    ).toHaveCount(1);
  });
});
