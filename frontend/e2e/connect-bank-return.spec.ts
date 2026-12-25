import {expect, type Page, type Request, type Route, test} from '@playwright/test';

import {mockAccounts} from './support/accounts-mocks';
import {json, mockShell} from './support/visual-baseline';

// Origin-agnostic glob: the production build calls the relative '/api/v1'.
const API = '**/api/v1';
const NOT_FOUND = 404;
const UNAUTHORIZED = 401;
const FOUND = 302;

// What the bank's callback redirects to: the pending connection's reference comes back as `state`.
const RETURN_PATH = '/accounts/list?finishConnect=enablebanking&code=bank-code&state=pending-ref';

async function mockAccountsPage(page: Page): Promise<void> {
  // Registered first so the specific routes below take precedence.
  await page.route(`${API}/**`, route => route.fulfill(json({})));
  await mockShell(page);
  await mockAccounts(page);
}

/** Answers the finalize call and keeps every request the page sent to it. */
async function mockFinalize(
  page: Page,
  provider: 'enablebanking' | 'truelayer',
  answer: {status: number; body: unknown} = {status: 200, body: {accountsConnected: 1}}
): Promise<Request[]> {
  const calls: Request[] = [];
  await page.route(`${API}/accounts/${provider}/finalize`, route => {
    calls.push(route.request());
    return route.fulfill({...json(answer.body), status: answer.status});
  });
  return calls;
}

test.describe('Bank link return', () => {
  test('the signed-in app finishes an Enable Banking link the bank handed back', async ({page}) => {
    await mockAccountsPage(page);
    const calls = await mockFinalize(page, 'enablebanking');

    await page.goto(RETURN_PATH);

    await expect(page.getByText('Bank connected. Syncing your accounts now.')).toBeVisible();
    expect(calls).toHaveLength(1);
    expect(calls[0].method()).toBe('POST');
    expect(calls[0].postDataJSON()).toEqual({code: 'bank-code', state: 'pending-ref'});
    // The one-time code leaves the address, so a reload or a shared link never sends it again.
    await expect(page).toHaveURL(/\/accounts\/list$/);

    await page.reload();
    await expect(page.getByRole('button', {name: /Connect/}).first()).toBeVisible();
    expect(calls).toHaveLength(1);
  });

  test('a TrueLayer link finishes through its own call, its values read back as the server escaped them', async ({
    page,
  }) => {
    await mockAccountsPage(page);
    const calls = await mockFinalize(page, 'truelayer');

    // The callback escapes with WebUtility.UrlEncode: a '+' in the value becomes %2B and a space becomes '+'.
    await page.goto('/accounts/list?finishConnect=truelayer&code=tl%2Bcode%2F1&state=tl+ref');

    await expect(page.getByText('Bank connected. Syncing your accounts now.')).toBeVisible();
    expect(calls.map(call => call.postDataJSON())).toEqual([{code: 'tl+code/1', state: 'tl ref'}]);
  });

  test('a link someone else started is refused and says so', async ({page}) => {
    await mockAccountsPage(page);
    await mockFinalize(page, 'enablebanking', {
      status: NOT_FOUND,
      body: {
        error: 'No Enable Banking consent you started matches this approval.',
        errorCode: 'ENABLEBANKING_CONNECTION_NOT_FOUND',
      },
    });

    await page.goto(RETURN_PATH);

    await expect(
      page.getByText('Connection failed: ENABLEBANKING_CONNECTION_NOT_FOUND')
    ).toBeVisible();
    await expect(page.getByText('Bank connected.')).toHaveCount(0);
    await expect(page).toHaveURL(/\/accounts\/list$/);
  });

  test('a browser that is signed out signs in first, then finishes the link', async ({page}) => {
    await mockAccountsPage(page);
    let signedIn = false;
    const signedOutUntilSignIn = async (route: Route): Promise<void> => {
      if (signedIn) {
        return route.fallback();
      }
      return route.fulfill({status: UNAUTHORIZED});
    };
    await page.route(`${API}/auth/me`, signedOutUntilSignIn);
    await page.route(`${API}/auth/refresh`, signedOutUntilSignIn);
    await page.route(`${API}/auth/methods`, route => route.fulfill(json({oidc: true})));
    let returnUrl: string | null = null;
    // Stands in for the identity provider: the API sends the person back to where sign-in began.
    await page.route(`${API}/auth/oidc/start**`, route => {
      returnUrl = new URL(route.request().url()).searchParams.get('returnUrl');
      signedIn = true;
      return route.fulfill({status: FOUND, headers: {location: returnUrl ?? '/'}});
    });
    const calls = await mockFinalize(page, 'enablebanking');

    await page.goto(RETURN_PATH);

    await expect(page.getByText('Bank connected. Syncing your accounts now.')).toBeVisible();
    expect(returnUrl).toBe(RETURN_PATH);
    expect(calls.map(call => call.postDataJSON())).toEqual([
      {code: 'bank-code', state: 'pending-ref'},
    ]);
  });
});
