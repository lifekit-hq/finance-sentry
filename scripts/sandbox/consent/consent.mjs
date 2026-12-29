// Walks a sandbox bank's consent pages in a headless browser and prints the code and state the bank
// hands back, as JSON on stdout. Run by scripts/sandbox/sync.py:
//   node consent.mjs <provider> <auth link> <redirect address> <screenshot path>
// Nothing listens at the redirect address: the browser's request to it is answered here and read.
// A page the walk cannot move past fails the run, naming the page and the buttons it showed, and
// leaves a screenshot at the given path.
import { chromium } from 'playwright';

const [provider, link, redirect, screenshot] = process.argv.slice(2);

// The sandbox banks' published test users: TrueLayer's Mock Bank takes john / doe; Enable Banking's S-Pankki
// sandbox takes the user its GET /aspsps lists under sandbox.users. (Enable Banking's Mock ASPSP cannot run
// unattended: its consent page signs in to the Enable Banking control panel as the account that owns the data.)
const USERS = {
  truelayer: { username: 'john', password: 'doe' },
  enablebanking: { username: 'customera', password: '12345678' },
};

// Buttons that move a consent forward, tried in this order; a page's other buttons (Cancel, Back) stay untouched.
const FORWARD = [
  /^(allow|agree|accept|approve|authori[sz]e|confirm|grant)/i,
  /^(continue|proceed|next|submit)/i,
  /^(sign in|log ?in)/i,
];
const MAX_STEPS = 12;

if (!(provider in USERS) || !link || !redirect || !screenshot) {
  console.error('usage: consent.mjs <truelayer|enablebanking> <auth link> <redirect address> <screenshot path>');
  process.exit(2);
}

const browser = await chromium.launch();
// English pages: the forward-button names below are English, and the banks otherwise answer in their own language.
const page = await browser.newPage({ locale: 'en-GB' });
let returned = null;
// A bank that returns through an HTTP redirect (Enable Banking's auth_redirect hop) reaches the address as a
// redirect, which page.route never sees: the request event does, and the refused page load after it is harmless.
page.on('request', (request) => {
  if (!returned && request.url().startsWith(redirect)) returned = new URL(request.url());
});
await page.route(
  (url) => url.href.startsWith(redirect),
  (route) => route.fulfill({ status: 200, contentType: 'text/plain', body: 'consent finished' }),
);

async function fillCredentials(user) {
  if (!user) return false;
  let filled = false;
  const username = page.locator('input[type="text"]:visible, input[type="email"]:visible, input[name*="user" i]:visible').first();
  const password = page.locator('input[type="password"]:visible').first();
  if ((await username.count()) && !(await username.inputValue())) {
    await username.fill(user.username);
    filled = true;
  }
  if ((await password.count()) && !(await password.inputValue())) {
    await password.fill(user.password);
    filled = true;
  }
  return filled;
}

// A bank's consent page asks which accounts to share and keeps its forward button disabled until one is
// picked: every account offered is picked.
async function tickBoxes() {
  const boxes = page.locator('input[type="checkbox"]:visible');
  for (let i = 0; i < (await boxes.count()); i++) {
    const box = boxes.nth(i);
    if ((await box.isEnabled()) && !(await box.isChecked())) await box.check({ force: true });
  }
}

async function pressForward() {
  const buttons = page.locator('button:visible, input[type="submit"]:visible, a[role="button"]:visible');
  const names = [];
  for (let i = 0; i < (await buttons.count()); i++) {
    const b = buttons.nth(i);
    names.push(((await b.innerText().catch(() => '')) || (await b.getAttribute('value')) || '').trim());
  }
  for (const pattern of FORWARD) {
    const i = names.findIndex((n) => pattern.test(n));
    if (i >= 0 && (await buttons.nth(i).isEnabled())) {
      await buttons.nth(i).click();
      return { pressed: names[i], names };
    }
  }
  return { pressed: null, names };
}

try {
  await page.goto(link, { waitUntil: 'domcontentloaded' });
  let stuck = null;
  for (let step = 0; step < MAX_STEPS && !returned; step++) {
    await page.waitForLoadState('networkidle', { timeout: 15000 }).catch(() => {});
    if (returned) break;
    await fillCredentials(USERS[provider]);
    await tickBoxes();
    const { pressed, names } = await pressForward();
    if (!pressed) {
      stuck = `no forward button on ${new URL(page.url()).host}${new URL(page.url()).pathname}; buttons: ${JSON.stringify(names)}`;
      await page.waitForTimeout(2000);
      continue;
    }
    stuck = null;
    await page.waitForTimeout(1000);
  }
  if (!returned) {
    throw new Error(stuck ?? `the bank did not return to ${redirect} after ${MAX_STEPS} steps`);
  }
  const q = returned.searchParams;
  console.log(JSON.stringify({ code: q.get('code'), state: q.get('state'), error: q.get('error') }));
} catch (e) {
  await page.screenshot({ path: screenshot, fullPage: true }).catch(() => {});
  console.error(String(e.message ?? e).split('\n')[0]);
  process.exitCode = 1;
} finally {
  await browser.close();
}
