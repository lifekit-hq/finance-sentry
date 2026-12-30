import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';
import {type AsyncStatus} from '@lifekit-hq/core';
import {ASYNC_STATE_SHOW_DELAY_MS, CmnDrawerService} from '@lifekit-hq/ui';
import {Subject} from 'rxjs';
import {describe, expect, it, onTestFinished, vi} from 'vitest';

import {type BudgetSummaryItem} from '../../models/budget/budget.model';
import {BudgetsStore} from '../../store/budgets/budgets.store';
import {BudgetsComponent} from './budgets.component';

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

function setup() {
  const store = {
    navigateToPeriod: vi.fn(),
    selectedYear: signal(2026),
    selectedMonth: signal(7),
  };
  TestBed.configureTestingModule({providers: [{provide: BudgetsStore, useValue: store}]});
  TestBed.overrideComponent(BudgetsComponent, {
    set: {providers: [{provide: BudgetsStore, useValue: store}], template: ''},
  });
  const component = TestBed.createComponent(BudgetsComponent).componentInstance;
  return {component, store};
}

describe('BudgetsComponent actions', () => {
  it('filters the ledger to the debits of the category within the selected month', () => {
    const {component} = setup();
    expect(component.transactionsParams('groceries')).toEqual({
      category: 'groceries',
      type: 'debit',
      from: '2026-07-01',
      to: '2026-07-31',
    });
  });

  it('links a counterparty-role line nowhere, since no category filter matches its spend', () => {
    const {component} = setup();
    expect(component.transactionsParams('HOUSEHOLD')).toBeNull();
  });

  it('navigates the store to the stepped month', () => {
    const {component, store} = setup();
    component.onMonthChange(new Date(2026, 8, 1));
    expect(store.navigateToPeriod).toHaveBeenCalledWith({year: 2026, month: 9});
  });
});

interface RenderOptions {
  status?: AsyncStatus;
  items?: BudgetSummaryItem[];
  totalEstimate?: number;
  totalSpent?: number;
  expectedMonthEnd?: number;
  hasEnoughHistory?: boolean;
  historyMonthsUsed?: number;
  skippedNote?: string | null;
  spendIncomplete?: boolean;
  isCurrentMonth?: boolean;
}

function render(options: RenderOptions = {}) {
  const items = options.items ?? [];
  const hasEnoughHistory = options.hasEnoughHistory ?? true;
  const store = {
    monthName: signal('September'),
    overBudgetCount: signal(items.filter(i => i.isOverBudget).length),
    overallPct: signal(0),
    selectedMonthDate: signal(new Date(2026, 8, 1)),
    selectedYear: signal(2026),
    selectedMonth: signal(9),
    status: signal<AsyncStatus>(options.status ?? 'idle'),
    loadSummary: vi.fn(),
    items: signal(items),
    totalEstimate: signal(options.totalEstimate ?? 150),
    totalSpent: signal(options.totalSpent ?? 100),
    expectedMonthEnd: signal(options.expectedMonthEnd ?? 150),
    hasEnoughHistory: signal(hasEnoughHistory),
    historyMonthsUsed: signal(options.historyMonthsUsed ?? 6),
    minHistoryMonths: signal(3),
    skippedNote: signal(options.skippedNote ?? null),
    spendIncomplete: signal(options.spendIncomplete ?? false),
    isCurrentMonth: signal(options.isCurrentMonth ?? true),
  };
  const drawer = {
    open: vi.fn(() => ({
      beforeClose$: new Subject<void>(),
      afterClosed: () => new Subject<void>(),
      close: vi.fn(),
    })),
  };
  TestBed.configureTestingModule({
    // Below 1280px the page opens a line's detail in the drawer; the detail has its own spec.
    providers: [provideRouter([]), {provide: CmnDrawerService, useValue: drawer}],
  });
  TestBed.overrideComponent(BudgetsComponent, {
    set: {providers: [{provide: BudgetsStore, useValue: store}]},
  });
  const fixture = TestBed.createComponent(BudgetsComponent);
  fixture.detectChanges();
  const host = fixture.nativeElement as HTMLElement;
  const text = host.textContent?.replace(/\s+/g, ' ') ?? '';
  return {fixture, host, store, text, drawer};
}

describe('BudgetsComponent estimate copy', () => {
  it('reads "<amount> left of <estimate>" under the estimate', () => {
    expect(render({items: [item()]}).text).toContain('$50.00 left of $150.00');
  });

  it('reads "<amount> over <estimate> estimate" past it', () => {
    const text = render({
      items: [item({spent: 171.2, remaining: -21.2, isOverBudget: true})],
    }).text;
    expect(text).toContain('$21.20 over $150.00 estimate');
    expect(text).not.toContain('over of');
  });

  it('headlines where the month is expected to end', () => {
    const {text, host} = render({items: [item()], expectedMonthEnd: 1430, totalEstimate: 1100});
    expect(text).toContain('Expected by month end');
    expect(host.querySelector('[data-testid="budgets-expected"]')?.textContent?.trim()).toBe(
      '$1,430.00'
    );
    expect(text).toContain('of $1,100.00 estimated');
  });

  it('calls a past month what was spent in it', () => {
    expect(render({items: [item()], isCurrentMonth: false}).text).toContain('Spent in September');
  });

  it('warns of an off-pace line on its row', () => {
    const {host} = render({
      items: [item({isOffPace: true, paceRatio: 1.71, projectedMonthEndSpend: 171})],
    });
    expect(host.querySelector('[data-testid="row-warning"]')?.textContent).toContain('Off pace');
  });

  it('says where each estimate comes from', () => {
    const text = render({
      items: [
        item(),
        item({category: 'LOAN_PAYMENTS', categoryLabel: 'Loans', source: 'commitment'}),
      ],
    }).text;
    expect(text).toContain('A typical month for you');
    expect(text).toContain('Fixed monthly charges');
  });

  it('shows spend with no estimate as spend, not as a zero budget', () => {
    const text = render({
      items: [
        item({
          category: 'MEDICAL',
          estimate: null,
          source: 'none',
          spent: 75,
          remaining: 0,
        }),
      ],
    }).text;
    expect(text).toContain('No estimate yet');
    expect(text).toContain('$75.00 spent');
    expect(text).not.toContain('left of');
  });
});

describe('BudgetsComponent months left out', () => {
  const NOTE = 'September 2026 and October 2026 are left out of these estimates.';

  it('says in plain words which months the estimates do not learn from', () => {
    const {host} = render({items: [item()], skippedNote: NOTE});
    expect(host.querySelector('[data-testid="budgets-skipped-note"]')?.textContent).toContain(NOTE);
  });

  it('shows no note when no month is left out', () => {
    expect(
      render({items: [item()]}).host.querySelector('[data-testid="budgets-skipped-note"]')
    ).toBeNull();
  });
});

describe('BudgetsComponent month with a bank-link gap', () => {
  it('says the month is partly unseen instead of letting a thin figure read as thrift', () => {
    const {host} = render({items: [item({spent: 12})], spendIncomplete: true});
    expect(host.querySelector('[data-testid="budgets-spend-incomplete"]')?.textContent).toContain(
      'only what reached the app'
    );
  });

  it('shows no such note when the month is whole', () => {
    expect(
      render({items: [item()]}).host.querySelector('[data-testid="budgets-spend-incomplete"]')
    ).toBeNull();
  });
});

describe('BudgetsComponent async states', () => {
  it('shows a skeleton while the month loads, never the empty copy', () => {
    vi.useFakeTimers();
    onTestFinished(() => {
      vi.useRealTimers();
    });
    const {fixture, host} = render({status: 'loading'});
    vi.advanceTimersByTime(ASYNC_STATE_SHOW_DELAY_MS);
    fixture.detectChanges();

    expect(host.querySelector('[data-testid="budgets-skeleton"]')).not.toBeNull();
    expect(host.textContent).not.toContain('Nothing to estimate');
  });

  it('shows the load error with a Retry that reloads the month', () => {
    const {host, store, fixture} = render({status: 'error'});

    expect(host.textContent).toContain('Failed to load the monthly estimates.');
    expect(host.textContent).not.toContain('Nothing to estimate');

    Array.from(host.querySelectorAll('button'))
      .find(b => b.textContent?.trim() === 'Retry')
      ?.click();
    fixture.detectChanges();

    expect(store.loadSummary).toHaveBeenCalledTimes(1);
  });

  it('replaces the cards with the error when the month fails to load', () => {
    const {host} = render({status: 'error', items: [item()]});

    expect(host.textContent).toContain('Failed to load the monthly estimates.');
    expect(host.textContent).not.toContain('Food & drink');
  });

  it('says when there is not enough history yet, and how much there is', () => {
    const {text} = render({hasEnoughHistory: false, historyMonthsUsed: 2});

    expect(text).toContain('Not enough history to estimate yet');
    expect(text).toContain('at least 3 months of bank history; 2 so far');
  });

  it('shows a quiet month as nothing to estimate, once there is enough history', () => {
    expect(render().text).toContain('Nothing to estimate for September');
  });

  it('still shows spend lines, with a short-history note, when history is too short', () => {
    const {host, text} = render({
      hasEnoughHistory: false,
      historyMonthsUsed: 2,
      items: [
        item({
          category: 'MEDICAL',
          categoryLabel: 'Medical',
          estimate: null,
          source: 'none',
        }),
      ],
    });
    expect(host.querySelector('[data-testid="budgets-short-history"]')).not.toBeNull();
    expect(text).toContain('Medical');
  });

  // FIS-153: tapping a row never leaves the page; below 1280px the detail is a bottom sheet.
  it('opens a pressed row in the sheet, the whole row one button', () => {
    const {fixture, host, drawer} = render({items: [item(), item({category: 'TRAVEL'})]});
    const rows = host.querySelectorAll('[data-testid="budget-row"]');

    expect(rows[1].querySelectorAll('button')).toHaveLength(1);
    rows[1].querySelector<HTMLButtonElement>('button')?.click();
    fixture.detectChanges();

    expect(fixture.componentInstance.selected()?.category).toBe('TRAVEL');
    expect(drawer.open).toHaveBeenCalledWith(
      expect.anything(),
      expect.objectContaining({title: 'Estimate'})
    );
  });

  it('steps with the arrow keys and stops at either end', () => {
    const {fixture} = render({items: [item(), item({category: 'TRAVEL'})]});
    const page = fixture.componentInstance;

    page.step(1);
    expect(page.selectedCategory()).toBe('FOOD_AND_DRINK');
    page.step(1);
    page.step(1);
    expect(page.selectedCategory()).toBe('TRAVEL');
    page.step(-1);
    expect(page.selectedCategory()).toBe('FOOD_AND_DRINK');
  });

  it('gives each row the 36px mark on its category colour', () => {
    const {host} = render({items: [item()]});

    const mark = host.querySelector<HTMLElement>(
      '[data-testid="budget-row"] [data-testid="budget-mark"]'
    );
    expect(mark?.textContent?.trim()).toBe('F');
    expect(mark?.className).toContain('size-9');
    expect(mark?.style.background).toBe('var(--color-chart-series-2)');
  });
});
