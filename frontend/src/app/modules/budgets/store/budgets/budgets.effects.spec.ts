import {HttpErrorResponse} from '@angular/common/http';
import {TestBed} from '@angular/core/testing';
import {of, throwError} from 'rxjs';
import {beforeEach, describe, expect, it, vi} from 'vitest';

import {type BudgetSummaryResponse} from '../../models/budget/budget.model';
import {BudgetsService} from '../../services/budgets.service';
import {budgetsEffects} from './budgets.effects';

const SUMMARY: BudgetSummaryResponse = {
  year: 2027,
  month: 4,
  items: [],
  totalEstimate: 0,
  totalSpent: 0,
  expectedMonthEnd: 0,
  hasEnoughHistory: true,
  historyMonthsUsed: 6,
  minHistoryMonths: 3,
  skippedMonths: [],
};
const FAILURE = () => throwError(() => new HttpErrorResponse({status: 500}));

function buildStore() {
  return {
    setSummary: vi.fn(),
    setLoading: vi.fn(),
    setSuccess: vi.fn(),
    setError: vi.fn(),
    setSelectedPeriod: vi.fn(),
    selectedYear: () => 2027,
    selectedMonth: () => 4,
  };
}

function buildService() {
  return {
    getBudgetSummary: vi.fn(),
  };
}

function effectsFor(
  service: ReturnType<typeof buildService>,
  store: ReturnType<typeof buildStore>
) {
  TestBed.configureTestingModule({providers: [{provide: BudgetsService, useValue: service}]});
  return TestBed.runInInjectionContext(() => budgetsEffects(store));
}

describe('budgetsEffects', () => {
  beforeEach(() => {
    TestBed.resetTestingModule();
  });

  it('loadSummary: shows loading then stores the month', () => {
    const store = buildStore();
    const service = buildService();
    service.getBudgetSummary.mockReturnValue(of(SUMMARY));

    effectsFor(service, store).loadSummary();

    expect(store.setLoading).toHaveBeenCalledTimes(1);
    expect(store.setSummary).toHaveBeenCalledWith(SUMMARY);
    expect(store.setSuccess).toHaveBeenCalledTimes(1);
    expect(store.setError).not.toHaveBeenCalled();
  });

  it('loadSummary: replaces the page with the error when the month fails', () => {
    const store = buildStore();
    const service = buildService();
    service.getBudgetSummary.mockReturnValue(FAILURE());

    effectsFor(service, store).loadSummary();

    expect(store.setError).toHaveBeenCalledWith(null);
    expect(store.setSuccess).not.toHaveBeenCalled();
  });

  it('navigateToPeriod: selects the month and shows loading while it is fetched', () => {
    const store = buildStore();
    const service = buildService();
    service.getBudgetSummary.mockReturnValue(of(SUMMARY));

    effectsFor(service, store).navigateToPeriod({year: 2027, month: 3});

    expect(store.setSelectedPeriod).toHaveBeenCalledWith(2027, 3);
    expect(store.setLoading).toHaveBeenCalledTimes(1);
    expect(store.setSummary).toHaveBeenCalledWith(SUMMARY);
  });

  it('navigateToPeriod: replaces the page with the error when the month fails', () => {
    const store = buildStore();
    const service = buildService();
    service.getBudgetSummary.mockReturnValue(FAILURE());

    effectsFor(service, store).navigateToPeriod({year: 2027, month: 3});

    expect(store.setError).toHaveBeenCalledTimes(1);
  });
});
