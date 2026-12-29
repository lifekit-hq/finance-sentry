import {type EnvironmentProviders, provideAppInitializer} from '@angular/core';
import {type ErrorReporterConfig, scrubData, scrubEvent} from '@lifekit-hq/core/monitoring';
import {init} from '@sentry/angular';

import {BUILD_RELEASE} from '../build-info';

const CONFIG_URL = '/error-reporter.json';
const CONFIG_TIMEOUT_MS = 2000;

/**
 * Reads the reporter's DSN, which the frontend container writes at start from the deploy's environment. A DSN cannot be part of the build: one image serves every deploy, and the address is the
 * tracker's own. Any failure, an unset DSN included, means no reporter.
 */
export async function loadErrorReporterConfig(
  fetcher: typeof fetch = fetch
): Promise<ErrorReporterConfig | null> {
  try {
    const response = await fetcher(CONFIG_URL, {
      cache: 'no-store',
      signal: AbortSignal.timeout(CONFIG_TIMEOUT_MS),
    });
    if (!response.ok) {
      return null;
    }
    const config = (await response.json()) as ErrorReporterConfig;
    return config.dsn ? config : null;
  } catch {
    return null;
  }
}

function startErrorReporter(
  config: ErrorReporterConfig,
  start: typeof init,
  release: string
): void {
  start({
    dsn: config.dsn ?? undefined,
    release: release || undefined,
    environment: config.environment,
    dataCollection: {
      userInfo: false,
      cookies: false,
      httpHeaders: false,
      httpBodies: [],
      urlQueryParams: false,
    },
    tracesSampleRate: 0,
    integrations: defaults => defaults.filter(integration => integration.name !== 'BrowserSession'),
    beforeSend: scrubEvent,
    beforeBreadcrumb: crumb =>
      crumb.category === 'ui.input'
        ? null
        : {...crumb, ...(crumb.data ? {data: scrubData(crumb.data)} : {})},
  });
}

/**
 * Starts the reporter beside the app, never in front of it: the initializer returns at once and the SDK starts when
 * the config arrives, so an error before that is not reported. The options are @lifekit-hq/core's
 * `provideErrorReporter` ones (errors only, no user, headers, bodies or query strings), with its scrubbers. The
 * release is the build's own commit, never the runtime file's: a cached old bundle must not report as the new one.
 */
export function provideDeferredErrorReporter(
  start: typeof init = init,
  release: string = BUILD_RELEASE
): EnvironmentProviders {
  return provideAppInitializer(() => {
    void loadErrorReporterConfig().then(config => {
      if (config?.dsn) {
        startErrorReporter(config, start, release);
      }
    });
  });
}
