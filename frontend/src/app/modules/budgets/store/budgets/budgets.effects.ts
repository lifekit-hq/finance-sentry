import {inject} from '@angular/core';
import {type Nullable} from '@lifekit-hq/ui';
import {rxMethod} from '@ngrx/signals/rxjs-interop';
import {catchError, EMPTY, pipe, switchMap, tap} from 'rxjs';

import {type BudgetSummaryResponse} from '../../models/budget/budget.model';
import {BudgetsService} from '../../services/budgets.service';

interface EffectsStore {
  setSummary: (summary: BudgetSummaryResponse) => void;
  setLoading: () => void;
  setSuccess: () => void;
  setError: (errorCode: Nullable<string>) => void;
  setSelectedPeriod: (year: number, month: number) => void;
  selectedYear: () => number;
  selectedMonth: () => number;
}

export function budgetsEffects(store: EffectsStore) {
  const service = inject(BudgetsService);

  const fetchSummary = () =>
    service.getBudgetSummary(store.selectedYear(), store.selectedMonth()).pipe(
      tap(res => {
        store.setSummary(res);
        store.setSuccess();
      })
    );

  const loadMonth = () =>
    fetchSummary().pipe(
      catchError(() => {
        store.setError(null);
        return EMPTY;
      })
    );

  return {
    loadSummary: rxMethod<void>(
      pipe(
        tap(() => store.setLoading()),
        switchMap(() => loadMonth())
      )
    ),

    navigateToPeriod: rxMethod<{year: number; month: number}>(
      pipe(
        tap(({year, month}) => {
          store.setSelectedPeriod(year, month);
          store.setLoading();
        }),
        switchMap(() => loadMonth())
      )
    ),
  };
}

export function budgetsHooks(store: {loadSummary: () => void}): void {
  store.loadSummary();
}
