import {SCREEN_BROWSER_ARGS} from '@lifekit-hq/tokens/screen';
import {defineConfig, devices} from '@playwright/test';

// E2E_PORT lets concurrent runs (separate worktrees on one box) each take their own port; CI keeps 4201.
const SPA_PORT = Number(process.env['E2E_PORT'] ?? 4201);

export default defineConfig({
  testDir: './e2e',
  // Live-stack smoke specs run via playwright.live.config.ts, never against serve.mjs; the screen
  // gates run via playwright.screens.config.ts, which owns their screenshot options.
  testIgnore: ['**/live/**', '**/screens/**'],
  fullyParallel: false,
  forbidOnly: !!process.env['CI'],
  // eslint-disable-next-line @typescript-eslint/no-magic-numbers
  retries: process.env['CI'] ? 2 : 0,
  workers: 1,
  reporter: [
    ['json', {outputFile: 'playwright-report/results.json'}],
    // The HTML reporter wipes its output folder on every run, so it must not share a directory
    // with results.json — otherwise the JSON artifact CI reads is deleted before it is consumed.
    ['html', {open: 'never', outputFolder: 'playwright-report/html'}],
  ],
  use: {
    baseURL: `http://localhost:${SPA_PORT}`,
    trace: 'on-first-retry',
    // The app registers a service worker; requests it handles bypass page.route() mocks.
    serviceWorkers: 'block',
    launchOptions: {
      // SCREEN_BROWSER_ARGS pins Chromium's raster, as the screen gates do, so the pixel specs here
      // draw one image of a page every run (docs/SCREEN-BASELINES.md in lifekit-common, "Why the
      // raster is pinned"). Without it, their anti-aliased edges flip between runs.
      args: ['--no-sandbox', '--disable-dev-shm-usage', ...SCREEN_BROWSER_ARGS],
    },
  },

  webServer: {
    command: 'node e2e/serve.mjs',
    url: `http://localhost:${SPA_PORT}`,
    reuseExistingServer: false,
    env: {PORT: String(SPA_PORT)},
  },

  projects: [
    {
      name: 'chromium',
      use: {...devices['Desktop Chrome']},
    },
  ],
});
