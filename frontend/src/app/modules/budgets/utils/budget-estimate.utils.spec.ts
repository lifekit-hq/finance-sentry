import {describe, expect, it} from 'vitest';

import {type BudgetSummaryItem} from '../models/budget/budget.model';
import {BudgetEstimateUtils} from './budget-estimate.utils';

function line(overrides: Partial<BudgetSummaryItem> = {}): BudgetSummaryItem {
  return {
    category: 'FOOD_AND_DRINK',
    categoryLabel: 'Food & drink',
    estimate: 150,
    source: 'history',
    spent: 100,
    remaining: 50,
    isOverBudget: false,
    currency: 'USD',
    paceRatio: 1,
    projectedMonthEndSpend: 100,
    isOffPace: false,
    expectedMonthEnd: 150,
    ...overrides,
  };
}

describe('BudgetEstimateUtils', () => {
  it('labels a month key', () => {
    expect(BudgetEstimateUtils.monthLabel('2026-09')).toBe('September 2026');
  });

  it('joins a list in plain words', () => {
    expect(BudgetEstimateUtils.joinList([])).toBe('');
    expect(BudgetEstimateUtils.joinList(['a'])).toBe('a');
    expect(BudgetEstimateUtils.joinList(['a', 'b'])).toBe('a and b');
    expect(BudgetEstimateUtils.joinList(['a', 'b', 'c'])).toBe('a, b and c');
  });

  it('says nothing when no month is left out', () => {
    expect(BudgetEstimateUtils.skippedNote([])).toBeNull();
  });

  it('names the months set aside by hand without explaining them away', () => {
    const note = BudgetEstimateUtils.skippedNote([
      {month: '2026-09', reason: 'excluded'},
      {month: '2026-10', reason: 'excluded'},
    ]);
    expect(note).toBe('September 2026 and October 2026 are left out of these estimates.');
  });

  it('explains a coverage gap separately and in the singular', () => {
    expect(BudgetEstimateUtils.skippedNote([{month: '2027-03', reason: 'coverage-gap'}])).toBe(
      'March 2027 is left out because the bank link has a gap there, so a missing month is not read as a cheap one.'
    );
  });

  it('gives both sentences when both reasons occur', () => {
    const note = BudgetEstimateUtils.skippedNote([
      {month: '2026-10', reason: 'excluded'},
      {month: '2027-03', reason: 'coverage-gap'},
    ]);
    expect(note).toContain('October 2026 is left out of these estimates');
    expect(note).toContain('March 2027 is left out because the bank link has a gap');
  });

  it('sends only category lines to the ledger, not the counterparty-role lines', () => {
    expect(BudgetEstimateUtils.hasTransactionCategory('FOOD_AND_DRINK')).toBe(true);
    expect(BudgetEstimateUtils.hasTransactionCategory('HOUSEHOLD')).toBe(false);
    expect(BudgetEstimateUtils.hasTransactionCategory('FAMILY_SUPPORT')).toBe(false);
  });

  it('measures the share of the estimate used', () => {
    expect(BudgetEstimateUtils.usedPct(50, 200)).toBe(25);
    expect(BudgetEstimateUtils.usedPct(300, 200)).toBe(100);
    expect(BudgetEstimateUtils.usedPct(10, 0)).toBe(100);
    expect(BudgetEstimateUtils.usedPct(0, 0)).toBe(0);
  });
});

describe('BudgetEstimateUtils.barColour', () => {
  it('colours the bar red over the estimate, amber near it, category colour otherwise', () => {
    expect(BudgetEstimateUtils.barColour(120, 100, 'FOOD_AND_DRINK')).toContain('error');
    expect(BudgetEstimateUtils.barColour(95, 100, 'FOOD_AND_DRINK')).toContain('warning');
    expect(BudgetEstimateUtils.barColour(85, 100, 'FOOD_AND_DRINK')).toBe(
      'var(--color-chart-series-2)'
    );
  });
});

// FIS-153: a Monthly estimates row in the concept's shape.
describe('BudgetEstimateUtils row', () => {
  it('warns worst first: over, then off pace, then near the limit', () => {
    expect(BudgetEstimateUtils.warning(line({isOverBudget: true, isOffPace: true}))).toBe('Over');
    expect(BudgetEstimateUtils.warning(line({isOffPace: true, spent: 140}))).toBe('Off pace');
    expect(BudgetEstimateUtils.warning(line({spent: 140}))).toBe('Near limit');
    expect(BudgetEstimateUtils.warning(line())).toBeNull();
    expect(BudgetEstimateUtils.warning(line({estimate: null, spent: 999}))).toBeNull();
  });

  it('leads with what is left, how far past, or the spend with no estimate', () => {
    expect(BudgetEstimateUtils.leadAmount(line())).toBe(50);
    expect(BudgetEstimateUtils.leadBasis(line())).toBe('left of $150.00');
    const over = line({spent: 171.2, remaining: -21.2, isOverBudget: true});
    expect(BudgetEstimateUtils.leadAmount(over)).toBeCloseTo(21.2);
    expect(BudgetEstimateUtils.leadBasis(over)).toBe('over $150.00 estimate');
    const unestimated = line({estimate: null, source: 'none', spent: 75, remaining: 0});
    expect(BudgetEstimateUtils.leadAmount(unestimated)).toBe(75);
    expect(BudgetEstimateUtils.leadBasis(unestimated)).toBe('spent');
  });

  it('names the spend, then where the estimate comes from', () => {
    expect(BudgetEstimateUtils.rowFacts(line())).toEqual([
      '$100.00 spent',
      'A typical month for you',
    ]);
    expect(BudgetEstimateUtils.rowFacts(line({source: 'commitment'}))).toEqual([
      '$100.00 spent',
      'Fixed monthly charges',
    ]);
    expect(BudgetEstimateUtils.rowFacts(line({estimate: null, source: 'none'}))).toEqual([
      'No estimate yet',
    ]);
  });
});
