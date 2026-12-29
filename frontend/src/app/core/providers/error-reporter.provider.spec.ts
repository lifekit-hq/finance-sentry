import {EnvironmentInjector} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';

import {loadErrorReporterConfig, provideDeferredErrorReporter} from './error-reporter.provider';

// The frontend container writes /error-reporter.json from the deploy's DSN (docker/error-reporter-entrypoint.sh).
describe('loadErrorReporterConfig', () => {
  const written = {
    dsn: 'https://0123456789abcdef0123456789abcdef@tracker.example:18898/4',
    environment: 'production',
  };

  it('returns the DSN and environment the container wrote', async () => {
    const fetcher = vi.fn(() => Promise.resolve(Response.json(written))) as unknown as typeof fetch;

    await expect(loadErrorReporterConfig(fetcher)).resolves.toEqual(written);
    expect(fetcher).toHaveBeenCalledWith(
      '/error-reporter.json',
      expect.objectContaining({cache: 'no-store'})
    );
  });

  it('returns null when the container wrote no DSN', async () => {
    const fetcher = (() => Promise.resolve(Response.json({}))) as unknown as typeof fetch;

    await expect(loadErrorReporterConfig(fetcher)).resolves.toBeNull();
  });

  it('returns null when the file is missing', async () => {
    const fetcher = (() =>
      Promise.resolve(new Response('', {status: 404}))) as unknown as typeof fetch;

    await expect(loadErrorReporterConfig(fetcher)).resolves.toBeNull();
  });

  it('returns null when the request fails, so the app still starts', async () => {
    const fetcher = (() =>
      Promise.reject(new TypeError('Failed to fetch'))) as unknown as typeof fetch;

    await expect(loadErrorReporterConfig(fetcher)).resolves.toBeNull();
  });
});

// The app must not wait on the tracker's config: a fetch that never answers leaves bootstrap unblocked.
describe('provideDeferredErrorReporter', () => {
  it('lets the app start while the config fetch is still pending', () => {
    const fetcher = vi.fn(() => new Promise<Response>(() => undefined));
    vi.stubGlobal('fetch', fetcher);
    TestBed.configureTestingModule({providers: [provideDeferredErrorReporter()]});

    expect(() => TestBed.inject(EnvironmentInjector)).not.toThrow();
    expect(fetcher).toHaveBeenCalledWith('/error-reporter.json', expect.anything());
    vi.unstubAllGlobals();
  });
});
