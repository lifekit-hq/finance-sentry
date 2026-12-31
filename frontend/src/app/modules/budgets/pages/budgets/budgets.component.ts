import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import {type Params} from '@angular/router';
import {
  AlertComponent,
  AsyncStateComponent,
  CardComponent,
  ListItemRowComponent,
  ListSectionComponent,
  MonthStepperComponent,
  type Nullable,
  PageComponent,
  PageScrollComponent,
  SkeletonComponent,
} from '@lifekit-hq/ui';

import {RowTextComponent} from '../../../../shared/components/row-text/row-text.component';
import {MoneyPipe} from '../../../../shared/pipes/money.pipe';
import {ConnectivityService} from '../../../../shared/services/connectivity.service';
import {ViewportService} from '../../../../shared/services/viewport.service';
import {AsyncViewUtils} from '../../../../shared/utils/async-view.utils';
import {DateUtils} from '../../../../shared/utils/date.utils';
import {BudgetDetailComponent} from '../../components/budget-detail/budget-detail.component';
import {BudgetMarkComponent} from '../../components/budget-mark/budget-mark.component';
import {BUDGETS_LOAD_ERROR_MESSAGE} from '../../constants/budget/budget.constants';
import {type BudgetSummaryItem} from '../../models/budget/budget.model';
import {BudgetsStore} from '../../store/budgets/budgets.store';
import {BudgetEstimateUtils} from '../../utils/budget-estimate.utils';

const SKELETON_ROWS = 3;

@Component({
  selector: 'fns-budgets',
  imports: [
    AlertComponent,
    AsyncStateComponent,
    BudgetDetailComponent,
    BudgetMarkComponent,
    CardComponent,
    ListItemRowComponent,
    ListSectionComponent,
    MoneyPipe,
    MonthStepperComponent,
    PageComponent,
    PageScrollComponent,
    RowTextComponent,
    SkeletonComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [BudgetsStore],
  templateUrl: './budgets.component.html',
})
export class BudgetsComponent {
  private readonly connectivity = inject(ConnectivityService);

  public readonly store = inject(BudgetsStore);
  public readonly viewport = inject(ViewportService);
  public readonly skeletonRows = SKELETON_ROWS;
  // The rows belong to one month, so a failed or pending month never keeps the previous
  // month's rows on screen (`hasData: false`): it shows the skeleton or the error instead.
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

  public readonly currentMonth = new Date();
  public readonly detailOpen = signal(false);
  public readonly selectedCategory = signal<Nullable<string>>(null);
  public readonly selected = computed(
    () => this.store.items().find(item => item.category === this.selectedCategory()) ?? null
  );
  public readonly kind = computed(() =>
    AsyncViewUtils.splitKind(this.view().status === 'loading', this.store.items().length)
  );

  constructor() {
    effect(() => {
      if (this.detailOpen() && !this.selected()) {
        untracked(() => this.detailOpen.set(false));
      }
    });
  }

  public select(item: BudgetSummaryItem): void {
    this.selectedCategory.set(item.category);
    this.detailOpen.set(true);
  }

  /** ArrowDown and ArrowUp in the list move the selection one row. */
  public step(direction: 1 | -1): void {
    const items = this.store.items();
    const current = items.findIndex(item => item.category === this.selectedCategory());
    const next = items[Math.min(items.length - 1, Math.max(0, current + direction))];
    if (next) {
      this.select(next);
    }
  }

  public facts(item: BudgetSummaryItem): string[] {
    return BudgetEstimateUtils.rowFacts(item);
  }

  public warning(item: BudgetSummaryItem): Nullable<string> {
    return BudgetEstimateUtils.warning(item);
  }

  public leadAmount(item: BudgetSummaryItem): number {
    return BudgetEstimateUtils.leadAmount(item);
  }

  public leadBasis(item: BudgetSummaryItem): string {
    return BudgetEstimateUtils.leadBasis(item);
  }

  /** The ledger filtered to the line's debits within the month; null for a line no category filter can find. */
  public transactionsParams(category: string): Nullable<Params> {
    if (!BudgetEstimateUtils.hasTransactionCategory(category)) {
      return null;
    }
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
