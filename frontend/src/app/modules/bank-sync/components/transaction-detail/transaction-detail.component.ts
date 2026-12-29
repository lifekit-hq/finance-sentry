import {DatePipe} from '@angular/common';
import {ChangeDetectionStrategy, Component, input, output} from '@angular/core';
import {RouterLink} from '@angular/router';
import {TagComponent} from '@lifekit-hq/ui';

import {AppRoute} from '../../../../shared/enums/app-route/app-route.enum';
import {MerchantCategoryPipe} from '../../../../shared/pipes/merchant-category.pipe';
import {type GlobalTransactionDto} from '../../models/transaction/transaction.model';
import {TransactionAmountPipe} from '../../pipes/transaction-amount.pipe';
import {TransactionAmountClassPipe} from '../../pipes/transaction-amount-class.pipe';

/** One transaction's detail, the same body in the ledger's side pane and in the drawer or sheet. */
@Component({
  selector: 'fns-transaction-detail',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    TagComponent,
    DatePipe,
    MerchantCategoryPipe,
    RouterLink,
    TransactionAmountClassPipe,
    TransactionAmountPipe,
  ],
  template: `
    <div class="flex flex-col gap-cmn-6 p-cmn-6">
      <!-- Amount hero -->
      <div class="text-center">
        <p [class]="tx() | transactionAmountClass" class="text-cmn-3xl font-bold tabular-nums">
          {{ tx() | transactionAmount }}
        </p>
        <p class="mt-cmn-1 text-cmn-sm text-text-secondary">
          {{ tx().postedDate ?? tx().date | date: 'longDate' }}
        </p>
      </div>

      <hr class="border-border-default" />

      <!-- Details grid -->
      <dl class="grid grid-cols-[auto_1fr] gap-x-cmn-4 gap-y-cmn-4 text-cmn-sm">
        <dt class="text-text-secondary">Description</dt>
        <dd class="font-medium text-text-primary">{{ tx().description }}</dd>

        <dt class="text-text-secondary">Account</dt>
        <dd>
          <a
            [routerLink]="transactionsRoute"
            [queryParams]="{account: tx().accountId}"
            (click)="navigated.emit()"
            class="text-accent-default hover:underline"
            data-testid="drawer-account-link"
            >{{ tx().bankName }}</a
          >
        </dd>

        <dt class="text-text-secondary">Status</dt>
        <dd>
          @if (tx().isPending) {
            <cmn-tag variant="warning">Pending</cmn-tag>
          } @else {
            <cmn-tag variant="success">Posted</cmn-tag>
          }
        </dd>

        @if (tx().merchantCategory; as category) {
          <dt class="text-text-secondary">Category</dt>
          <dd>
            <a
              [routerLink]="transactionsRoute"
              [queryParams]="{category}"
              (click)="navigated.emit()"
              data-testid="drawer-category-link"
            >
              <cmn-tag variant="neutral">{{ category | merchantCategory }}</cmn-tag>
            </a>
          </dd>
        }

        @if (tx().transactionType) {
          <dt class="text-text-secondary">Type</dt>
          <dd class="capitalize text-text-primary">{{ tx().transactionType }}</dd>
        }
      </dl>

      <hr class="border-border-default" />

      <!-- Notes (read-only placeholder) -->
      <div>
        <p class="mb-cmn-2 text-cmn-xs font-medium uppercase tracking-wider text-text-disabled">
          Notes
        </p>
        <div
          class="min-h-[5rem] rounded-cmn-md border border-border-default bg-surface-bg px-cmn-3 py-cmn-2 text-cmn-sm text-text-disabled"
        >
          No notes added
        </div>
      </div>
    </div>
  `,
})
export class TransactionDetailComponent {
  public readonly tx = input.required<GlobalTransactionDto>();
  /** A link in the detail left the transaction for another list, so a drawer around it can close. */
  public readonly navigated = output<void>();
  public readonly transactionsRoute = AppRoute.Transactions;
}
