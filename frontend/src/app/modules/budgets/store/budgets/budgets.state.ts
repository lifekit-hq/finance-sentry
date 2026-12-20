import {type Nullable} from '@lifekit-hq/ui';

import {type BudgetSummaryResponse} from '../../models/budget/budget.model';

export interface BudgetsState {
  summary: Nullable<BudgetSummaryResponse>;
  selectedYear: number;
  selectedMonth: number;
}

const now = new Date();

export const initialBudgetsState: BudgetsState = {
  summary: null,
  selectedYear: now.getFullYear(),
  selectedMonth: now.getMonth() + 1,
};
