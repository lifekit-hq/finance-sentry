import {
  createEnvironmentInjector,
  EnvironmentInjector,
  type EnvironmentProviders,
  inject,
  provideEnvironmentInitializer,
} from '@angular/core';
import {type ErrorReporterConfig, provideErrorReporter} from '@lifekit-hq/core/monitoring';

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

/** The release is the build's own commit, never the runtime file's: a cached old bundle must not report as the new one. */
export function provideAppErrorReporter(config: ErrorReporterConfig | null): EnvironmentProviders {
  return provideErrorReporter(config && {...config, release: BUILD_RELEASE || undefined});
}

/**
 * Starts the reporter beside the app, never in front of it: the config is fetched while the app boots, and the
 * reporter's providers then run in a child injector, which starts the SDK. An error before that is not reported.
 */
export function provideDeferredErrorReporter(): EnvironmentProviders {
  return provideEnvironmentInitializer(() => {
    const parent = inject(EnvironmentInjector);
    void loadErrorReporterConfig().then(config => {
      if (config) {
        createEnvironmentInjector([provideAppErrorReporter(config)], parent);
      }
    });
  });
}
