import {TestBed} from '@angular/core/testing';

import {type Subscription} from '../../models/subscription/subscription.model';
import {SubscriptionDetailComponent} from './subscription-detail.component';

const NETFLIX: Subscription = {
  id: 's1',
  merchantName: 'Netflix',
  cadence: 'monthly',
  averageAmount: 12.99,
  lastKnownAmount: 12.99,
  monthlyEquivalent: 12.99,
  currency: 'EUR',
  lastChargeDate: '2026-08-17',
  nextExpectedDate: '2026-09-17',
  status: 'active',
  occurrenceCount: 14,
  kind: 'subscription',
  termCount: null,
  endDate: null,
  startDate: null,
  remainingPayments: null,
  isManual: false,
  isTracked: true,
  latestPriceChange: {
    oldAmount: 9.99,
    newAmount: 12.99,
    changePercent: 30.03,
    chargeDate: '2026-06-15',
  },
  category: 'entertainment',
  iconId: null,
};

function render(row: Subscription = NETFLIX) {
  const fixture = TestBed.createComponent(SubscriptionDetailComponent);
  fixture.componentRef.setInput('row', row);
  fixture.componentRef.setInput('facts', ['Monthly', 'next 17 Sept']);
  fixture.componentRef.setInput('actions', [
    {id: 'charges', label: 'View charges', icon: 'Receipt'},
    {id: 'dismiss', label: 'Dismiss', icon: 'X', destructive: true},
  ]);
  fixture.detectChanges();
  const host = fixture.nativeElement as HTMLElement;
  const text = (id: string) =>
    host.querySelector(`[data-testid="${id}"]`)?.textContent?.replace(/\s+/g, ' ').trim();
  return {fixture, host, text};
}

// FIS-153 (the FIS-116 concept): a subscription's detail, in the pane or the sheet, says what the row
// says and carries the actions its row's menu held.
describe('SubscriptionDetailComponent', () => {
  it('names the row, its facts and what it costs a month', () => {
    const {host, text} = render();

    expect(text('subscription-detail-name')).toBe('Netflix');
    expect(
      Array.from(host.querySelectorAll('[data-testid="subscription-detail-facts"] span')).map(
        fact => fact.textContent?.trim()
      )
    ).toEqual(['Monthly', 'next 17 Sept']);
    expect(text('subscription-detail-amount')).toBe('€12.99');
  });

  it('says the last price change with both amounts', () => {
    const {text} = render();

    expect(text('subscription-detail-price')).toBe('Up 30% on 15 Jun: was €9.99, now €12.99');
  });

  it('says nothing of a price that never changed', () => {
    const {host} = render({...NETFLIX, latestPriceChange: null});

    expect(host.querySelector('[data-testid="subscription-detail-price"]')).toBeNull();
  });

  it('hands the chosen action to the page', () => {
    const {fixture, host} = render();
    const chosen: string[] = [];
    fixture.componentInstance.action.subscribe(id => chosen.push(id));

    host.querySelector<HTMLElement>('[data-testid="subscription-action-dismiss"] button')?.click();

    expect(chosen).toEqual(['dismiss']);
  });
});
