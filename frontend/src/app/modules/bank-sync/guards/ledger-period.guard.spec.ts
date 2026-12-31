import {TestBed} from '@angular/core/testing';
import {
  type ActivatedRouteSnapshot,
  convertToParamMap,
  provideRouter,
  Router,
  type UrlTree,
} from '@angular/router';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {ledgerPeriodGuard} from './ledger-period.guard';

function run(query: Record<string, string>): boolean | UrlTree {
  TestBed.configureTestingModule({providers: [provideRouter([])]});
  const route = {queryParamMap: convertToParamMap(query)};
  return TestBed.runInInjectionContext(() =>
    ledgerPeriodGuard(route as unknown as ActivatedRouteSnapshot, {} as never)
  ) as boolean | UrlTree;
}

describe('ledgerPeriodGuard', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-09-15T12:30:00Z'));
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('opens a bare ledger on this month so far', () => {
    const result = run({});

    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe(
      '/transactions?from=2026-09-01&to=2026-09-15'
    );
  });

  it.each<Record<string, string>>([
    {account: 'acc-1'},
    {q: 'tesco'},
    {type: 'credit'},
    {to: '2026-09-30'},
  ])('keeps the ledger a link asked for (%o)', query => {
    expect(run(query)).toBe(true);
  });
});
