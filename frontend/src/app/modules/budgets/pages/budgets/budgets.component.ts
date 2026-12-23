import {ChangeDetectionStrategy, Component, computed, inject} from '@angular/core';
import {type Params, RouterLink} from '@angular/router';
import {
  AlertComponent,
  AsyncStateComponent,
  CardComponent,
  MonthStepperComponent,
  PageComponent,
  PageScrollComponent,
  SkeletonComponent,
  TagComponent,
} from '@lifekit-hq/ui';

import {AppRoute} from '../../../../shared/enums/app-route/app-route.enum';
import {MoneyPipe} from '../../../../shared/pipes/money.pipe';
import {ConnectivityService} from '../../../../shared/services/connectivity.service';
import {AsyncViewUtils} from '../../../../shared/utils/async-view.utils';
import {CategoryColourUtils} from '../../../../shared/utils/category-colour.utils';
import {ChartColorUtils} from '../../../../shared/utils/chart-color.utils';
import {DateUtils} from '../../../../shared/utils/date.utils';
import {
  BUDGET_NEAR_LIMIT_PCT,
  BUDGETS_LOAD_ERROR_MESSAGE,
} from '../../constants/budget/budget.constants';
import {BudgetsStore} from '../../store/budgets/budgets.store';
import {BudgetEstimateUtils} from '../../utils/budget-estimate.utils';

const PCT_MAX = 100;
const SKELETON_CARDS = 3;

@Component({
  selector: 'fns-budgets',
  imports: [
    PageComponent,
    PageScrollComponent,
    RouterLink,
    AlertComponent,
    AsyncStateComponent,
    CardComponent,
    MoneyPipe,
    MonthStepperComponent,
    SkeletonComponent,
    TagComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [BudgetsStore],
  templateUrl: './budgets.component.html',
})
export class BudgetsComponent {
  private readonly connectivity = inject(ConnectivityService);

  public readonly store = inject(BudgetsStore);
  public readonly transactionsRoute = AppRoute.Transactions;
  public readonly skeletonCards = Array.from({length: SKELETON_CARDS});
  // The cards belong to one month, so a failed or pending month never keeps the previous
  // month's cards on screen (`hasData: false`): it shows the skeleton or the error instead.
  public readonly view = computed(() =>
    AsyncViewUtils.resolve({
      isLoading: this.store.status() === 'loading',
      hasData: false,
      errorMessage: this.store.status() === 'error' ? BUDGETS_LOAD_ERROR_MESSAGE : '',
      offline: this.connectivity.offline(),
      lastSyncedAt: null,
    })
  );
  // An empty month is either "not enough history yet" (nothing can be estimated) or a quiet month.
  public readonly emptyMessage = computed(() =>
    this.store.hasEnoughHistory()
      ? 'Nothing to estimate for ' + this.store.monthName()
      : 'Not enough history to estimate yet'
  );
  public readonly emptySubMessage = computed(() =>
    this.store.hasEnoughHistory()
      ? 'No category has a typical amount or any spending this month.'
      : `Estimates are learned from at least ${this.store.minHistoryMonths()} months of bank history; ${this.store.historyMonthsUsed()} so far.`
  );

  public readonly nearLimitPct = BUDGET_NEAR_LIMIT_PCT;
  public readonly currentMonth = new Date();

  public categoryColor(category: string): string {
    return ChartColorUtils.css(CategoryColourUtils.of(category));
  }

  public barPct(spent: number, estimate: number): number {
    return BudgetEstimateUtils.usedPct(spent, estimate);
  }

  public pacePct(paceRatio: number): number {
    return Math.round(paceRatio * PCT_MAX);
  }

  public barColor(spent: number, estimate: number, category: string): string {
    if (spent > estimate) {
      return 'var(--color-status-error)';
    }
    if (this.barPct(spent, estimate) >= BUDGET_NEAR_LIMIT_PCT) {
      return 'var(--color-status-warning)';
    }
    return this.categoryColor(category);
  }

  public hasTransactions(category: string): boolean {
    return BudgetEstimateUtils.hasTransactionCategory(category);
  }

  public transactionsParams(category: string): Params {
    const year = this.store.selectedYear();
    const month = this.store.selectedMonth();
    const from = DateUtils.isoDateUtc(new Date(Date.UTC(year, month - 1, 1)));
    const to = DateUtils.isoDateUtc(new Date(Date.UTC(year, month, 0)));
    return {category, type: 'debit', from, to};
  }

  public onMonthChange(month: Date): void {
    this.store.navigateToPeriod({year: month.getFullYear(), month: month.getMonth() + 1});
  }
}
