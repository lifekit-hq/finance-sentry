import {describe, expect, it} from 'vitest';

import {MERCHANT_SERIES_STEPS} from '../constants/subscription/subscription.constants';
import {type Subscription} from '../models/subscription/subscription.model';
import {SubscriptionUtils} from './subscription.utils';

describe('SubscriptionUtils.getMerchantColor', () => {
  it('returns a chart-series token for a normal name', () => {
    const color = SubscriptionUtils.getMerchantColor('Netflix');
    expect(color).toMatch(/^var\(--color-chart-series-\d\)$/);
  });

  it('keys only onto the steps white initials read on', () => {
    const allowed = MERCHANT_SERIES_STEPS.map(step => `var(--color-chart-series-${step})`);
    for (const name of ['Netflix', 'Spotify', 'Gym', 'iCloud', 'Disney+', 'Vodafone', 'Bolt']) {
      expect(allowed).toContain(SubscriptionUtils.getMerchantColor(name));
    }
  });

  it('returns the same color for the same name (deterministic)', () => {
    expect(SubscriptionUtils.getMerchantColor('Spotify')).toBe(
      SubscriptionUtils.getMerchantColor('Spotify')
    );
  });

  it('returns different colors for different names', () => {
    expect(SubscriptionUtils.getMerchantColor('Netflix')).not.toBe(
      SubscriptionUtils.getMerchantColor('Gym')
    );
  });

  it('returns fallback color for empty string', () => {
    expect(SubscriptionUtils.getMerchantColor('')).toBe('var(--color-chart-series-9)');
  });
});

describe('SubscriptionUtils.daysUntil', () => {
  const now = new Date('2026-10-01T12:00:00Z').getTime();

  it('rounds a partial day up', () => {
    expect(SubscriptionUtils.daysUntil('2026-10-04T00:00:00Z', now)).toBe(3);
  });

  it('is zero on the same instant', () => {
    expect(SubscriptionUtils.daysUntil('2026-10-01T12:00:00Z', now)).toBe(0);
  });

  it('is negative for a past date', () => {
    expect(SubscriptionUtils.daysUntil('2026-09-29T12:00:00Z', now)).toBe(-2);
  });
});

describe('SubscriptionUtils.installmentProgress', () => {
  it('shows paid, term and remaining for a fixed-term plan', () => {
    expect(
      SubscriptionUtils.installmentProgress({
        occurrenceCount: 3,
        termCount: 12,
        remainingPayments: 9,
      })
    ).toEqual(['3 / 12 paid', '9 left']);
  });

  it('omits the remainder when it is unknown', () => {
    expect(
      SubscriptionUtils.installmentProgress({
        occurrenceCount: 3,
        termCount: 12,
        remainingPayments: null,
      })
    ).toEqual(['3 / 12 paid']);
  });

  it('counts payments when there is no term', () => {
    expect(
      SubscriptionUtils.installmentProgress({
        occurrenceCount: 1,
        termCount: null,
        remainingPayments: null,
      })
    ).toEqual(['1 payment']);
    expect(
      SubscriptionUtils.installmentProgress({
        occurrenceCount: 4,
        termCount: null,
        remainingPayments: null,
      })
    ).toEqual(['4 payments']);
  });
});

describe('SubscriptionUtils.chargesQuery', () => {
  it('searches a detected row by its statement name', () => {
    expect(SubscriptionUtils.chargesQuery({isManual: false, merchantName: ' Netflix '})).toBe(
      'Netflix'
    );
  });

  it('returns null for a hand-typed label, a composed top-up name, or a blank name', () => {
    expect(SubscriptionUtils.chargesQuery({isManual: true, merchantName: 'Car loan'})).toBeNull();
    expect(
      SubscriptionUtils.chargesQuery({isManual: false, merchantName: 'Mobile top-up 0057'})
    ).toBeNull();
    expect(SubscriptionUtils.chargesQuery({isManual: false, merchantName: '  '})).toBeNull();
  });
});

// FIS-153 (the FIS-116 concept): a row's facts stand apart by a gap, never a dot, so each is its own
// fact: the cadence and the next charge, or an installment's progress.
describe('SubscriptionUtils.facts', () => {
  const netflix: Subscription = {
    id: 's1',
    merchantName: 'Netflix',
    cadence: 'monthly',
    averageAmount: 15.99,
    lastKnownAmount: 15.99,
    monthlyEquivalent: 15.99,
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
    latestPriceChange: null,
    category: 'entertainment',
    iconId: null,
  };
  const phonePlan: Subscription = {
    ...netflix,
    id: 'i1',
    merchantName: 'Phone plan',
    kind: 'installment',
    occurrenceCount: 12,
    termCount: 24,
    remainingPayments: 12,
    nextExpectedDate: '2026-10-01',
  };

  it('says the cadence and the next charge of an active subscription', () => {
    expect(SubscriptionUtils.facts(netflix, 'later')).toEqual(['Monthly', 'next 17 Sept']);
  });

  it('says when a missed charge was expected', () => {
    expect(SubscriptionUtils.facts(netflix, 'missed')).toEqual(['Monthly', 'expected 17 Sept']);
  });

  it('says only the cadence of a row that follows no charges', () => {
    expect(SubscriptionUtils.facts({...netflix, isTracked: false}, 'unlinked')).toEqual([
      'Monthly',
    ]);
  });

  it("says an installment's progress and next payment, or that it follows no charges", () => {
    expect(SubscriptionUtils.facts(phonePlan, 'installment')).toEqual([
      '12 / 24 paid',
      '12 left',
      'next 1 Oct',
    ]);
    expect(SubscriptionUtils.facts({...phonePlan, isTracked: false}, 'installment')).toEqual([
      '12 / 24 paid',
      '12 left',
      'not linked to transactions',
    ]);
  });

  it('says a completed installment is done after its payments', () => {
    expect(SubscriptionUtils.facts(phonePlan, 'completed')).toEqual(['12 payments', 'done']);
  });
});
