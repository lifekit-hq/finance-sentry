import {TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';
import {beforeEach, describe, expect, it} from 'vitest';

import {type BudgetSummaryItem} from '../../models/budget/budget.model';
import {BudgetDetailComponent} from './budget-detail.component';

function item(overrides: Partial<BudgetSummaryItem> = {}): BudgetSummaryItem {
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

// FIS-153: Monthly estimates open a line in the shared pane or sheet; its card moved here.
describe('BudgetDetailComponent', () => {
  const PARAMS = {category: 'FOOD_AND_DRINK', type: 'debit', from: '2026-09-01', to: '2026-09-30'};

  const render = (line: BudgetSummaryItem, params: Record<string, string> | null = PARAMS) => {
    const fixture = TestBed.createComponent(BudgetDetailComponent);
    fixture.componentRef.setInput('item', line);
    fixture.componentRef.setInput('transactionsParams', params);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    return {host, text: host.textContent?.replace(/\s+/g, ' ') ?? ''};
  };

  beforeEach(() => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({providers: [provideRouter([])]});
  });

  it('leads with what is left of the estimate, the bar and the spend', () => {
    const {host, text} = render(item());

    expect(host.querySelector('[data-testid="budget-detail-amount"]')?.textContent?.trim()).toBe(
      '$50.00'
    );
    expect(text).toContain('left of $150.00');
    expect(text).toContain('$100.00 spent');
    expect(text).toContain('A typical month for you');
    expect(
      host.querySelector<HTMLElement>('[data-testid="budget-detail-bar"]')?.style.width
    ).toMatch(/^66\.66/);
  });

  it('says how far past its estimate a line is, in the warning colour', () => {
    const {host, text} = render(item({spent: 171.2, remaining: -21.2, isOverBudget: true}));

    expect(host.querySelector('[data-testid="budget-detail-amount"]')?.className).toContain(
      'text-status-error'
    );
    expect(text).toContain('$21.20');
    expect(text).toContain('over $150.00 estimate');
    expect(host.querySelector('[data-testid="budget-detail-warning"]')?.textContent).toContain(
      'Over'
    );
  });

  it('says where an off-pace line is heading', () => {
    const {text} = render(item({isOffPace: true, paceRatio: 1.71, projectedMonthEndSpend: 171}));

    expect(text).toContain('On track to finish the month at 171% of the estimate ($171.00)');
  });

  it('says nothing about pace when the line is on pace', () => {
    expect(render(item()).text).not.toContain('On track to finish');
  });

  it('shows spend with no estimate as spend, with no bar', () => {
    const {host, text} = render(item({estimate: null, source: 'none', spent: 75, remaining: 0}));

    expect(text).toContain('$75.00 spent');
    expect(text).toContain('No estimate yet');
    expect(host.querySelector('[data-testid="budget-detail-bar"]')).toBeNull();
  });

  it("links to the month's debit transactions in the category", () => {
    const {host} = render(item());

    expect(host.querySelector('a[data-testid="budget-category-link"]')?.getAttribute('href')).toBe(
      '/transactions?category=FOOD_AND_DRINK&type=debit&from=2026-09-01&to=2026-09-30'
    );
  });

  it('offers no link for a line no category filter can find', () => {
    const {host} = render(item({category: 'HOUSEHOLD', categoryLabel: 'Household'}), null);

    expect(host.querySelector('[data-testid="budget-category-link"]')).toBeNull();
    expect(host.querySelector('[data-testid="budget-detail-name"]')?.textContent).toContain(
      'Household'
    );
  });
});
