import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';
import {of} from 'rxjs';
import {describe, expect, it} from 'vitest';

import {provideErrorMessages} from '../../../../core/providers/error-messages.provider';
import {type NetWorthBridgeResponse} from '../../models/net-worth-bridge/net-worth-bridge.model';
import {NET_WORTH_BRIDGE_WINDOW} from '../../providers/net-worth-bridge-window.provider';
import {BankSyncService} from '../../services/bank-sync.service';
import {NetWorthWhyMovedComponent} from './net-worth-why-moved.component';

const bridge = (overrides: Partial<NetWorthBridgeResponse> = {}): NetWorthBridgeResponse => ({
  from: '2026-07-01',
  to: '2026-10-01',
  startValue: 10_000,
  endValue: 11_000,
  savings: 600,
  investmentReturn: 300,
  market: 300,
  income: 0,
  fees: 0,
  taxes: 0,
  fxTranslation: 100,
  revaluation: 0,
  newlyLinked: 0,
  unlinked: 0,
  residual: 0,
  residualAboveTolerance: false,
  quality: 'COMPLETE',
  reasons: [],
  currency: 'USD',
  ...overrides,
});

function render(
  response: NetWorthBridgeResponse,
  change: number | null = response.endValue === null || response.startValue === null
    ? null
    : response.endValue - response.startValue
): HTMLElement {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideErrorMessages(),
      {provide: BankSyncService, useValue: {getNetWorthBridge: () => of(response)}},
      {provide: NET_WORTH_BRIDGE_WINDOW, useValue: signal({from: '2026-07-01', to: '2026-10-01'})},
    ],
  });
  const fixture = TestBed.createComponent(NetWorthWhyMovedComponent);
  fixture.componentRef.setInput('period', 'Last 3 months');
  fixture.componentRef.setInput('change', change);
  fixture.componentRef.setInput('detailsParams', {from: '2026-07-01', to: '2026-10-01', months: 3});
  fixture.detectChanges();
  return fixture.nativeElement as HTMLElement;
}

const text = (el: Element | null | undefined): string =>
  el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

describe('NetWorthWhyMovedComponent', () => {
  // The period stands apart from the title by a gap, never a dot (docs/design/patterns.md, Row).
  it('names the window it explains', () => {
    const heading = render(bridge()).querySelector('h2');

    expect(text(heading)).toBe('Why it moved Last 3 months');
    expect(text(heading?.querySelector('span'))).toBe('Last 3 months');
  });

  it('reads the move as what you saved and markets, then the change', () => {
    const el = render(bridge({fxTranslation: 0, endValue: 10_900}));
    const amount = (key: string): string =>
      text(
        el.querySelector(
          `[data-testid="net-worth-why-moved-${key}"] [data-testid="net-worth-why-moved-amount"]`
        )
      );

    expect(amount('savings')).toBe('+$600');
    expect(amount('investmentReturn')).toBe('+$300');
    expect(el.querySelector('[data-testid="net-worth-why-moved-fxTranslation"]')).toBeNull();
    expect(text(el.querySelector('[data-testid="net-worth-why-moved-change"]'))).toBe(
      'Change +$900'
    );
    expect(el.querySelector('[data-testid="net-worth-why-moved-change-note"]')).toBeNull();
  });

  it('holds the total row with a dash while the page has no change to state', () => {
    const el = render(bridge({endValue: 11_250}), null);

    expect(text(el.querySelector('[data-testid="net-worth-why-moved-change"]'))).toBe('Change —');
    expect(el.querySelector('[data-testid="net-worth-why-moved-change-note"]')).toBeNull();
  });

  it('leads each line with an icon, ahead of its label', () => {
    const el = render(bridge());

    for (const key of ['savings', 'investmentReturn']) {
      const line = el.querySelector(`[data-testid="net-worth-why-moved-${key}"]`);
      const icon = line?.querySelector('cmn-icon');
      const label = line?.querySelector('span.font-medium');

      expect(icon, key).not.toBeNull();
      expect(icon?.compareDocumentPosition(label as Node), key).toBe(
        Node.DOCUMENT_POSITION_FOLLOWING
      );
    }
  });

  it('notes what the change holds beyond the two lines', () => {
    const el = render(bridge({endValue: 11_250, newlyLinked: 250}));

    expect(text(el.querySelector('[data-testid="net-worth-why-moved-change-note"]'))).toBe(
      'Includes +$350 from currency moves, accounts linked or removed, revaluations and moves not yet explained.'
    );
  });

  it('says why there is nothing to explain instead of drawing zeros', () => {
    const el = render(
      bridge({
        startValue: null,
        endValue: null,
        savings: null,
        investmentReturn: null,
        fxTranslation: null,
        residual: null,
        quality: 'UNAVAILABLE',
        reasons: [{code: 'SHORT_HISTORY'}],
      })
    );

    expect(el.querySelector('[data-testid="net-worth-why-moved-unavailable"]')).not.toBeNull();
    expect(el.querySelector('[data-testid="net-worth-why-moved-change"]')).toBeNull();
  });

  it('says the figures are estimates, with a link to Breakdown, when the bridge is degraded', () => {
    const el = render(bridge({quality: 'DEGRADED', reasons: [{code: 'FX_STALE'}]}));

    expect(text(el.querySelector('[data-testid="net-worth-why-moved-estimate"]'))).toContain(
      'These figures are estimates'
    );
    expect(
      el.querySelector('[data-testid="net-worth-why-moved-estimate-link"]')?.getAttribute('href')
    ).toBe('/dashboard/breakdown?from=2026-07-01&to=2026-10-01&months=3');
  });

  it('says the figures are estimates when the residual is above tolerance', () => {
    const el = render(bridge({residualAboveTolerance: true, residual: 400, endValue: 11_400}));

    expect(el.querySelector('[data-testid="net-worth-why-moved-estimate"]')).not.toBeNull();
  });

  it('does not call exact figures estimates', () => {
    expect(
      render(bridge()).querySelector('[data-testid="net-worth-why-moved-estimate"]')
    ).toBeNull();
  });

  it('links to the full statement in Breakdown for the same window', () => {
    const link = render(bridge()).querySelector('[data-testid="net-worth-why-moved-details"]');

    expect(link?.getAttribute('href')).toBe(
      '/dashboard/breakdown?from=2026-07-01&to=2026-10-01&months=3'
    );
  });
});
