import {Injectable} from '@angular/core';
import {ApiService} from '@lifekit-hq/core';
import {type Observable} from 'rxjs';

import {type BudgetSummaryResponse} from '../models/budget/budget.model';

@Injectable({providedIn: 'root'})
export class BudgetsService extends ApiService {
  constructor() {
    super('budgets');
  }

  public getBudgetSummary(year?: number, month?: number): Observable<BudgetSummaryResponse> {
    return this.get<BudgetSummaryResponse>('summary', {year, month});
  }
}
