import {formatDate} from '@angular/common';
import {ChangeDetectionStrategy, Component, computed, input, output} from '@angular/core';
import {RouterLink} from '@angular/router';
import {
  IconComponent,
  InstitutionAvatarComponent,
  MenuComponent,
  type MenuItem,
  type Nullable,
  TagComponent,
} from '@lifekit-hq/ui';

import {APP_LOCALE} from '../../../../shared/constants/date/date.constants';
import {AppRoute} from '../../../../shared/enums/app-route/app-route.enum';
import {type CategoryModel} from '../../../../shared/models/category/category.model';
import {InstitutionLogoPipe} from '../../../../shared/pipes/institution-logo.pipe';
import {MerchantCategoryPipe} from '../../../../shared/pipes/merchant-category.pipe';
import {MoneyPipe} from '../../../../shared/pipes/money.pipe';
import {type MerchantSpend} from '../../models/dashboard/merchant-spend.model';
import {type GlobalTransactionDto} from '../../models/transaction/transaction.model';
import {TransactionAmountPipe} from '../../pipes/transaction-amount.pipe';
import {TransactionAmountClassPipe} from '../../pipes/transaction-amount-class.pipe';
import {LedgerPeriodUtils} from '../../utils/ledger-period.utils';

/** A bare date, or a provider that sends only the day and stamps it at midnight: no time of day. */
const DAY_ONLY = /^\d{4}-\d{2}-\d{2}$|T00:00:00(\.0+)?(Z|\+00:00)?$/;
/** A merchant line over this row alone would only repeat its amount. */
const MERCHANT_LINE_MIN_ROWS = 2;

/**
 * One transaction's detail, the same body in the ledger's side pane and in the drawer or sheet: its
 * mark, name and when, the amount, then account, category with Change category, status, and what
 * the same merchant came to.
 */
@Component({
  selector: 'fns-transaction-detail',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    IconComponent,
    InstitutionAvatarComponent,
    InstitutionLogoPipe,
    MenuComponent,
    MoneyPipe,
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

        @if (tx().merchantCategory || notSpending() || categoryItems().length > 0) {
          <dt class="text-text-secondary">Category</dt>
          <dd class="flex flex-col items-start gap-cmn-2">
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
            } @else if (categoryItems().length > 0) {
              <!-- Only the categories its figures allow: the same group, so no total moves. -->
              <cmn-menu
                [items]="categoryItems()"
                (itemSelect)="categoryChange.emit($event.id)"
                ariaLabel="Change category"
                triggerClass="min-h-cmn-size-sm gap-cmn-1 border border-cmn-btn-secondary-border bg-cmn-btn-secondary px-cmn-3 py-cmn-1 font-label text-cmn-sm text-cmn-btn-secondary-fg shadow-cmn-btn [font-weight:var(--cmn-btn-weight)] hover:bg-cmn-btn-secondary-hover"
                panelClass="max-h-80 overflow-y-auto"
                data-testid="detail-change-category"
              >
                <span>Change category</span>
                <cmn-icon name="ChevronDown" size="sm" aria-hidden="true" />
              </cmn-menu>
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

      <!--
        Its own list under the facts, not a row of theirs: it lands after them, and a row with this
        longer label would widen their label column as it arrived.
      -->
      @if (merchantLine(); as line) {
        <dl class="flex flex-col gap-cmn-1 text-cmn-sm" data-testid="detail-merchant">
          <dt class="text-text-secondary" data-testid="detail-merchant-label">
            {{ line.label }} {{ line.since }}
          </dt>
          <dd class="tabular-nums text-text-primary" data-testid="detail-merchant-spend">
            {{ line.spend.amount | money: line.spend.currency }} across
            {{ line.spend.count }} payments
          </dd>
        </dl>
      }
    </div>
  `,
})
export class TransactionDetailComponent {
  public readonly tx = input.required<GlobalTransactionDto>();
  /** The ledger's spending summary leaves this debit out: the detail says so beside its category. */
  public readonly notSpending = input(false);
  /** What this row's merchant came to from a day through today; null while unknown or for none. */
  public readonly merchantSpend = input<Nullable<MerchantSpend>>(null);
  /** The categories this row may move to (its change group); none hides Change category. */
  public readonly categoryChoices = input<CategoryModel[]>([]);
  /** The category key chosen under Change category. */
  public readonly categoryChange = output<string>();
  public readonly categoryItems = computed<MenuItem[]>(() =>
    this.categoryChoices().map(c => ({id: c.key, label: c.label}))
  );
  /** What the merchant came to, named only when it has more rows than this one. */
  public readonly merchantLine = computed(() => {
    const spend = this.merchantSpend();
    if (!spend || spend.count < MERCHANT_LINE_MIN_ROWS) {
      return null;
    }
    return {
      spend,
      label: spend.direction === 'in' ? 'From this payer' : 'At this merchant',
      since: LedgerPeriodUtils.sinceLabel(spend.from),
    };
  });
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
