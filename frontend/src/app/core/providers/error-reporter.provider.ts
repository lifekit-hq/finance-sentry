import {type EnvironmentProviders} from '@angular/core';
import {type ErrorReporterConfig, provideErrorReporter} from '@lifekit-hq/core/monitoring';

const CONFIG_URL = '/error-reporter.json';
const CONFIG_TIMEOUT_MS = 2000;

/**
 * Reads the reporter's DSN and release, which the frontend container writes at start from the deploy's
 * environment. A DSN cannot be part of the build: one image serves every deploy, and the address is the
 * tracker's own. Any failure, an unset DSN included, means no reporter: the app never waits on this.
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

export function provideAppErrorReporter(config: ErrorReporterConfig | null): EnvironmentProviders {
  return provideErrorReporter(config);
}
