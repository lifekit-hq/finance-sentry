import {type BudgetSummaryResponse} from '../../../modules/budgets/models/budget/budget.model';
import {type SubscriptionSummary} from '../../../modules/subscriptions/models/subscription/subscription.model';
import {MoreFactUtils} from './more-fact.utils';

// The agreed concept's More page gives each page past the phone tabs one fact: "On track",
// "$142.37 a month", "12 names", "1 to review".
describe('MoreFactUtils', () => {
  const line = (category: string, estimate: number, spent: number) => ({
    category,
    categoryLabel: category,
    estimate,
    source: 'history' as const,
    spent,
    remaining: estimate - spent,
    isOverBudget: spent > estimate,
    currency: 'USD',
    paceRatio: spent / estimate,
    projectedMonthEndSpend: spent * 2,
    isOffPace: spent * 2 > estimate,
    expectedMonthEnd: Math.max(estimate, spent * 2),
  });

  // Mid-November: groceries and dining within their estimates, a month expected to end at $1,180.
  const november: BudgetSummaryResponse = {
    year: 2026,
    month: 11,
    items: [line('Groceries', 600, 280), line('Dining out', 250, 190)],
    totalEstimate: 1050,
    totalSpent: 470,
    expectedMonthEnd: 940,
    hasEnoughHistory: true,
    historyMonthsUsed: 4,
    minHistoryMonths: 3,
    skippedMonths: [],
  };

  describe('Monthly estimates', () => {
    it('says On track while no line is past its estimate and the month ends within the total', () => {
      expect(MoreFactUtils.estimates(november)).toBe('On track');
    });

    it('says Off pace when the month is expected to end past the total estimate', () => {
      expect(MoreFactUtils.estimates({...november, expectedMonthEnd: 1180})).toBe('Off pace');
    });

    it('counts the lines past their estimate ahead of the pace', () => {
      const transportOver = {
        ...november,
        items: [...november.items, line('Transport', 120, 135)],
        expectedMonthEnd: 1180,
      };

      expect(MoreFactUtils.estimates(transportOver)).toBe('1 over estimate');
    });

    it('says nothing without enough history to estimate from', () => {
      expect(
        MoreFactUtils.estimates({...november, hasEnoughHistory: false, historyMonthsUsed: 1})
      ).toBeNull();
    });

    it('says nothing for a month with no lines', () => {
      expect(MoreFactUtils.estimates({...november, items: []})).toBeNull();
    });

    it('never says On track while a bank link gap hides part of the spend', () => {
      expect(MoreFactUtils.estimates({...november, spendIncomplete: true})).toBeNull();
    });

    it('still counts a line past its estimate while a gap hides part of the spend', () => {
      const gapped = {
        ...november,
        items: [...november.items, line('Transport', 120, 135)],
        spendIncomplete: true,
      };

      expect(MoreFactUtils.estimates(gapped)).toBe('1 over estimate');
    });
  });

  describe('Subscriptions', () => {
    const bucket = {
      next12Months: 0,
      remainingCommitment: null,
      hasUnknownSchedule: false,
    };
    const summary: SubscriptionSummary = {
      subscriptions: {...bucket, monthly: 34.22, next12Months: 410.64, activeCount: 4},
      installments: {...bucket, monthly: 42, next12Months: 378, activeCount: 1},
      combined: {...bucket, monthly: 76.22, next12Months: 788.64, activeCount: 5},
      potentiallyCancelledCount: 0,
      currency: 'USD',
    };

    it('says what subscriptions and installments cost a month together', () => {
      expect(MoreFactUtils.subscriptions(summary)).toBe('$76.22 a month');
    });

    it('says the total in the summary currency', () => {
      expect(MoreFactUtils.subscriptions({...summary, currency: 'EUR'})).toBe('€76.22 a month');
    });

    it('says nothing while nothing is active', () => {
      const none = {...summary, combined: {...summary.combined, monthly: 0, activeCount: 0}};

      expect(MoreFactUtils.subscriptions(none)).toBeNull();
    });
  });

  it('counts the watched names', () => {
    expect(MoreFactUtils.watchlist(12)).toBe('12 names');
    expect(MoreFactUtils.watchlist(1)).toBe('1 name');
    expect(MoreFactUtils.watchlist(0)).toBeNull();
  });

  it('counts what waits for a verdict', () => {
    expect(MoreFactUtils.toReview(1)).toBe('1 to review');
    expect(MoreFactUtils.toReview(0)).toBeNull();
  });
});
