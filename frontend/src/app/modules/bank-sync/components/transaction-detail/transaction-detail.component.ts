import {formatDate} from '@angular/common';
import {ChangeDetectionStrategy, Component, computed, input, output} from '@angular/core';
import {RouterLink} from '@angular/router';
import {InstitutionAvatarComponent, TagComponent} from '@lifekit-hq/ui';

import {APP_LOCALE} from '../../../../shared/constants/date/date.constants';
import {AppRoute} from '../../../../shared/enums/app-route/app-route.enum';
import {InstitutionLogoPipe} from '../../../../shared/pipes/institution-logo.pipe';
import {MerchantCategoryPipe} from '../../../../shared/pipes/merchant-category.pipe';
import {type GlobalTransactionDto} from '../../models/transaction/transaction.model';
import {TransactionAmountPipe} from '../../pipes/transaction-amount.pipe';
import {TransactionAmountClassPipe} from '../../pipes/transaction-amount-class.pipe';

/** A bare date, or a provider that sends only the day and stamps it at midnight: no time of day. */
const DAY_ONLY = /^\d{4}-\d{2}-\d{2}$|T00:00:00(\.0+)?(Z|\+00:00)?$/;

/**
 * One transaction's detail, the same body in the ledger's side pane and in the drawer or sheet: its
 * mark, name and when, the amount, then account, category and status.
 */
@Component({
  selector: 'fns-transaction-detail',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    InstitutionAvatarComponent,
    InstitutionLogoPipe,
    TagComponent,
    MerchantCategoryPipe,
    RouterLink,
    TransactionAmountClassPipe,
    TransactionAmountPipe,
  ],
  template: `
    <div class="flex flex-col gap-cmn-6">
      <div class="flex items-center gap-cmn-3">
        <cmn-institution-avatar
          [name]="tx().bankName"
          [logoUrl]="tx().bankName | institutionLogo"
          size="lg"
        />
        <div class="min-w-0">
          <h2
            class="truncate font-headline text-cmn-lg font-semibold text-text-primary"
            data-testid="detail-name"
          >
            {{ tx().description }}
          </h2>
          <p class="text-cmn-sm text-text-secondary" data-testid="detail-when">{{ when() }}</p>
        </div>
      </div>

      <p
        [class]="notSpending() ? 'text-text-secondary' : (tx() | transactionAmountClass)"
        class="text-cmn-3xl font-bold tabular-nums"
        data-testid="detail-amount"
      >
        {{ tx() | transactionAmount }}
      </p>

      <dl class="grid grid-cols-[auto_1fr] gap-x-cmn-4 gap-y-cmn-4 text-cmn-sm">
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

        @if (tx().merchantCategory || notSpending()) {
          <dt class="text-text-secondary">Category</dt>
          <dd class="flex flex-col items-start gap-cmn-1">
            @if (tx().merchantCategory; as category) {
              <a
                [routerLink]="transactionsRoute"
                [queryParams]="{category}"
                (click)="navigated.emit()"
                data-testid="drawer-category-link"
              >
                <cmn-tag variant="neutral">{{ category | merchantCategory }}</cmn-tag>
              </a>
            }
            @if (notSpending()) {
              <span class="text-text-secondary" data-testid="detail-not-spending"
                >Not counted as spending</span
              >
            }
          </dd>
        }

        <dt class="text-text-secondary">Status</dt>
        <dd>
          @if (tx().isPending) {
            <cmn-tag variant="warning">Pending</cmn-tag>
          } @else {
            <cmn-tag variant="success">Settled</cmn-tag>
          }
        </dd>
      </dl>
    </div>
  `,
})
export class TransactionDetailComponent {
  public readonly tx = input.required<GlobalTransactionDto>();
  /** The ledger's spending summary leaves this debit out: the detail says so beside its category. */
  public readonly notSpending = input(false);
  /** The day it posted, with the time when the provider sent one ("15 Sept 2026 at 09:12"). */
  public readonly when = computed(() => {
    const raw = this.tx().postedDate ?? this.tx().date;
    const day = formatDate(raw, 'd MMM y', APP_LOCALE);
    return DAY_ONLY.test(raw) ? day : `${day} at ${formatDate(raw, 'HH:mm', APP_LOCALE)}`;
  });
  /** A link in the detail left the transaction for another list, so a drawer around it can close. */
  public readonly navigated = output<void>();
  public readonly transactionsRoute = AppRoute.Transactions;
}
