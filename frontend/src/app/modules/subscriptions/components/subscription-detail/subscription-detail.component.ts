import {DatePipe, DecimalPipe} from '@angular/common';
import {ChangeDetectionStrategy, Component, input, output} from '@angular/core';
import {ButtonComponent, type MenuItem} from '@lifekit-hq/ui';

import {MoneyPipe} from '../../../../shared/pipes/money.pipe';
import {type Subscription} from '../../models/subscription/subscription.model';
import {SubscriptionMarkComponent} from '../subscription-mark/subscription-mark.component';

/**
 * One subscription or installment, the same body in the pane beside the list from 1280px and in the
 * sheet below it: its mark, name and facts, what it costs a month, its last price change, and the
 * actions its row offers.
 */
@Component({
  selector: 'fns-subscription-detail',
  imports: [ButtonComponent, DatePipe, DecimalPipe, MoneyPipe, SubscriptionMarkComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'block'},
  template: `
    <div class="flex flex-col gap-cmn-6" data-testid="subscription-detail">
      <div class="flex items-center gap-cmn-3">
        <fns-subscription-mark [row]="row()" />
        <div class="min-w-0 flex-1">
          <h2
            class="truncate font-headline text-cmn-lg font-semibold text-text-primary"
            data-testid="subscription-detail-name"
          >
            {{ row().merchantName || 'Unknown' }}
          </h2>
          <p
            class="flex flex-wrap gap-x-cmn-3 text-cmn-sm text-text-secondary"
            data-testid="subscription-detail-facts"
          >
            @for (fact of facts(); track $index) {
              <span>{{ fact }}</span>
            }
          </p>
        </div>
      </div>

      <div>
        <p
          class="text-cmn-3xl font-bold tabular-nums text-text-primary"
          data-testid="subscription-detail-amount"
        >
          {{ row().monthlyEquivalent | money: row().currency }}
        </p>
        <p class="text-cmn-sm text-text-secondary">a month</p>
      </div>

      @if (row().latestPriceChange; as change) {
        @let raised = change.newAmount > change.oldAmount;
        @let percent = raised ? change.changePercent : -change.changePercent;
        <p class="text-cmn-sm text-text-primary" data-testid="subscription-detail-price">
          <span [class.text-status-success]="!raised" [class.text-status-warning]="raised"
            >{{ raised ? 'Up' : 'Down' }} {{ percent | number: '1.0-0' }}%</span
          >
          on {{ change.chargeDate | date: 'd MMM' }}: was
          {{ change.oldAmount | money: row().currency }}, now
          {{ change.newAmount | money: row().currency }}
        </p>
      }

      @if (actions().length > 0) {
        <div class="flex flex-wrap gap-cmn-3">
          @for (item of actions(); track item.id) {
            <cmn-button
              [variant]="item.destructive ? 'danger-tertiary' : 'secondary'"
              [icon]="item.icon ?? null"
              [attr.data-testid]="'subscription-action-' + item.id"
              (clicked)="action.emit(item.id)"
              >{{ item.label }}</cmn-button
            >
          }
        </div>
      }
    </div>
  `,
})
export class SubscriptionDetailComponent {
  public readonly row = input.required<Subscription>();
  /** The row's fact line, the same as its row says. */
  public readonly facts = input<string[]>([]);
  /** What can be done with the row: viewing its charges, linking, a term, done, dismiss or restore. */
  public readonly actions = input<MenuItem[]>([]);
  public readonly action = output<string>();
}
