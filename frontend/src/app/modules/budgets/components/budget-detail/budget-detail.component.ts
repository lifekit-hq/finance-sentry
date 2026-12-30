import {ChangeDetectionStrategy, Component, computed, input} from '@angular/core';
import {type Params, RouterLink} from '@angular/router';
import {IconComponent, type Nullable} from '@lifekit-hq/ui';

import {AppRoute} from '../../../../shared/enums/app-route/app-route.enum';
import {MoneyPipe} from '../../../../shared/pipes/money.pipe';
import {BUDGET_SOURCE_LINE} from '../../constants/budget/budget.constants';
import {type BudgetSummaryItem} from '../../models/budget/budget.model';
import {BudgetEstimateUtils} from '../../utils/budget-estimate.utils';
import {BudgetMarkComponent} from '../budget-mark/budget-mark.component';

const PCT_MAX = 100;

/**
 * One category's estimate for the month, the same body in the pane beside the list from 1280px and in the
 * sheet below it: what is left of it, the bar, where the estimate comes from, where the month is heading and
 * the month's transactions in that category.
 */
@Component({
  selector: 'fns-budget-detail',
  imports: [BudgetMarkComponent, IconComponent, MoneyPipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'block'},
  template: `
    @let line = item();
    <div class="flex flex-col gap-cmn-6" data-testid="budget-detail">
      <div class="flex items-center gap-cmn-3">
        <fns-budget-mark [category]="line.category" [label]="line.categoryLabel" />
        <div class="min-w-0 flex-1">
          <h2
            class="truncate font-headline text-cmn-lg font-semibold text-text-primary"
            data-testid="budget-detail-name"
          >
            {{ line.categoryLabel }}
          </h2>
          <p class="flex flex-wrap gap-x-cmn-3 text-cmn-sm text-text-secondary">
            @if (warning(); as warning) {
              <span
                class="flex items-center gap-cmn-1 text-status-warning"
                data-testid="budget-detail-warning"
              >
                <cmn-icon name="TriangleAlert" size="sm" aria-hidden="true" />{{ warning }}
              </span>
            }
            <span data-testid="budget-source">{{ source() }}</span>
          </p>
        </div>
      </div>

      <div>
        <p
          [class.text-status-error]="line.isOverBudget"
          [class.text-text-primary]="!line.isOverBudget"
          class="text-cmn-3xl font-bold tabular-nums"
          data-testid="budget-detail-amount"
        >
          {{ leadAmount() | money }}
        </p>
        <p class="text-cmn-sm text-text-secondary" data-testid="budget-detail-basis">
          {{ leadBasis() }}
        </p>
      </div>

      @if (line.estimate !== null) {
        <div>
          <div class="h-2.5 overflow-hidden rounded-full bg-surface-raised">
            <div
              [style.width.%]="usedPct()"
              [style.background]="barColour()"
              class="h-full rounded-full"
              data-testid="budget-detail-bar"
            ></div>
          </div>
          <p class="mt-cmn-1 text-cmn-sm text-text-secondary">{{ line.spent | money }} spent</p>
        </div>
      }

      @if (line.isOffPace) {
        <p class="text-cmn-sm text-status-warning" data-testid="budget-detail-pace">
          On track to finish the month at {{ pacePct() }}% of the estimate ({{
            line.projectedMonthEndSpend | money
          }})
        </p>
      }

      @if (transactionsParams(); as params) {
        <a
          [routerLink]="transactionsRoute"
          [queryParams]="params"
          class="text-cmn-sm font-medium text-accent-default hover:underline"
          data-testid="budget-category-link"
        >
          See this month's {{ line.categoryLabel }} transactions
        </a>
      }
    </div>
  `,
})
export class BudgetDetailComponent {
  public readonly item = input.required<BudgetSummaryItem>();
  /** The ledger filter for the line's month; null for a line no category filter can find. */
  public readonly transactionsParams = input<Nullable<Params>>(null);

  public readonly transactionsRoute = AppRoute.Transactions;
  public readonly warning = computed(() => BudgetEstimateUtils.warning(this.item()));
  public readonly source = computed(() => BUDGET_SOURCE_LINE[this.item().source]);
  public readonly leadAmount = computed(() => BudgetEstimateUtils.leadAmount(this.item()));
  public readonly leadBasis = computed(() => BudgetEstimateUtils.leadBasis(this.item()));
  public readonly usedPct = computed(() => {
    const {spent, estimate} = this.item();
    return estimate === null ? 0 : BudgetEstimateUtils.usedPct(spent, estimate);
  });
  public readonly barColour = computed(() => {
    const {spent, estimate, category} = this.item();
    return estimate === null ? '' : BudgetEstimateUtils.barColour(spent, estimate, category);
  });
  public readonly pacePct = computed(() => Math.round(this.item().paceRatio * PCT_MAX));
}
