import {ChangeDetectionStrategy, Component, computed, input} from '@angular/core';

import {BudgetEstimateUtils} from '../../utils/budget-estimate.utils';

/**
 * A line's 36px mark, on its row and in its detail: the label's initial on the category's fixed colour.
 * The initial is large bold text (20px) because no one text colour reaches 4.5:1 on every category
 * colour; as large text it needs 3:1, which the inverse text (white in light, near-black in dark) has on
 * every category colour.
 */
@Component({
  selector: 'fns-budget-mark',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'flex size-9 shrink-0'},
  template: `
    <span
      [style.background]="colour()"
      class="flex size-9 items-center justify-center rounded-cmn-md text-cmn-lg font-bold text-text-inverse"
      aria-hidden="true"
      data-testid="budget-mark"
      >{{ initial() }}</span
    >
  `,
})
export class BudgetMarkComponent {
  public readonly category = input.required<string>();
  public readonly label = input.required<string>();

  public readonly colour = computed(() => BudgetEstimateUtils.categoryColour(this.category()));
  public readonly initial = computed(() => this.label().charAt(0).toUpperCase());
}
