import {ApplicationInitStatus} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {scrubEvent} from '@lifekit-hq/core/monitoring';
import {afterEach, describe, expect, it, vi} from 'vitest';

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

describe('provideDeferredErrorReporter', () => {
  const written = {
    dsn: 'https://0123456789abcdef0123456789abcdef@tracker.example:18898/4',
    environment: 'production',
  };

  const init = vi.fn();
  const RELEASE = '51927935b78ead941949c73478eb941dd7f0d059';

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.clearAllMocks();
  });

  it('starts the SDK with the DSN, the environment and the build release once the config arrives', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(() => Promise.resolve(Response.json(written)))
    );
    TestBed.configureTestingModule({providers: [provideDeferredErrorReporter(init, RELEASE)]});
    await TestBed.inject(ApplicationInitStatus).donePromise;

    await vi.waitFor(() => expect(init).toHaveBeenCalledTimes(1));
    expect(init).toHaveBeenCalledWith(
      expect.objectContaining({
        dsn: written.dsn,
        environment: 'production',
        release: RELEASE,
        tracesSampleRate: 0,
        beforeSend: scrubEvent,
        dataCollection: {
          userInfo: false,
          cookies: false,
          httpHeaders: false,
          httpBodies: [],
          urlQueryParams: false,
        },
      })
    );
  });

  it('does not start the SDK when the container wrote no DSN', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(() => Promise.resolve(Response.json({})))
    );
    TestBed.configureTestingModule({providers: [provideDeferredErrorReporter(init, RELEASE)]});
    await TestBed.inject(ApplicationInitStatus).donePromise;
    await new Promise(resolve => setTimeout(resolve));

    expect(init).not.toHaveBeenCalled();
  });

  it('does not hold the app start while the config fetch is pending', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(() => new Promise<Response>(() => undefined))
    );
    TestBed.configureTestingModule({providers: [provideDeferredErrorReporter(init, RELEASE)]});

    await expect(TestBed.inject(ApplicationInitStatus).donePromise).resolves.toBeUndefined();
    expect(init).not.toHaveBeenCalled();
  });
});
