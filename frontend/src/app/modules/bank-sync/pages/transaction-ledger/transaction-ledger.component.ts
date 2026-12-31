import {DecimalPipe} from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  CUSTOM_ELEMENTS_SCHEMA,
  inject,
  linkedSignal,
  signal,
} from '@angular/core';
import {Router, RouterLink} from '@angular/router';
import {
  AlertComponent,
  AllocationBarComponent,
  ASYNC_STATE_MIN_DISPLAY_MS,
  ASYNC_STATE_SHOW_DELAY_MS,
  AsyncStateComponent,
  ButtonComponent,
  ChipComponent,
  EmptyStateComponent,
  FilterBarComponent,
  FilterBarSheetDirective,
  IconComponent,
  InstitutionAvatarComponent,
  ListItemRowComponent,
  ListSectionComponent,
  type Nullable,
  PageComponent,
  PageScrollComponent,
  SkeletonComponent,
} from '@lifekit-hq/ui';

import {RowTextComponent} from '../../../../shared/components/row-text/row-text.component';
import {AppRoute} from '../../../../shared/enums/app-route/app-route.enum';
import {InstitutionLogoPipe} from '../../../../shared/pipes/institution-logo.pipe';
import {MerchantCategoryPipe} from '../../../../shared/pipes/merchant-category.pipe';
import {MoneyPipe} from '../../../../shared/pipes/money.pipe';
import {ConnectivityService} from '../../../../shared/services/connectivity.service';
import {ViewportService} from '../../../../shared/services/viewport.service';
import {CategoryStore} from '../../../../shared/store/categories/categories.store';
import {AsyncViewUtils} from '../../../../shared/utils/async-view.utils';
import {CategoryChangeUtils} from '../../../../shared/utils/category-change.utils';
import {CategoryColourUtils} from '../../../../shared/utils/category-colour.utils';
import {ChartColorUtils} from '../../../../shared/utils/chart-color.utils';
import {DateUtils} from '../../../../shared/utils/date.utils';
import {MerchantCategoryUtils} from '../../../../shared/utils/merchant-category.utils';
import {TransactionDetailComponent} from '../../components/transaction-detail/transaction-detail.component';
import {TransactionFilterSheetComponent} from '../../components/transaction-filter-sheet/transaction-filter-sheet.component';
import {LEDGER_PERIODS} from '../../constants/ledger-period/ledger-period.constants';
import {
  type LedgerMonthChip,
  type LedgerPeriod,
} from '../../models/ledger-period/ledger-period.model';
import {
  type GlobalTransactionDto,
  type TransactionType,
} from '../../models/transaction/transaction.model';
import {
  type AppliedTransactionFilter,
  EMPTY_TRANSACTION_FILTER,
  type TransactionFilterSelection,
} from '../../models/transaction/transaction-filter.model';
import {TransactionAmountPipe} from '../../pipes/transaction-amount.pipe';
import {TransactionAmountClassPipe} from '../../pipes/transaction-amount-class.pipe';
import {TransactionLedgerStore} from '../../store/transaction-ledger/transaction-ledger.store';
import {DashboardRangeUtils} from '../../utils/dashboard-range.utils';
import {LedgerPeriodUtils} from '../../utils/ledger-period.utils';
import {TransactionGroupUtils} from '../../utils/transaction-group.utils';
import {
  LEDGER_ALL_TIME_OUTFLOW_PHRASE,
  LEDGER_CUSTOM_RANGE_OUTFLOW_PHRASE,
  LEDGER_PERIOD_EMPTY_PHRASES,
  LEDGER_PERIOD_OUTFLOW_PHRASES,
} from './transaction-ledger.constants';

const SKELETON_SECTIONS = 2;
const MONTHS_PER_YEAR = 12;
const SKELETON_ROWS_PER_SECTION = 4;
/** The lead's bar names the largest categories; the rest share one segment, so the lead stays short. */
const LEAD_CATEGORIES = 3;
const OTHER_CATEGORIES_COLOUR = 'var(--color-border-strong)';

@Component({
  selector: 'fns-transaction-ledger',
  imports: [
    PageComponent,
    PageScrollComponent,
    RouterLink,
    AlertComponent,
    AllocationBarComponent,
    ChipComponent,
    IconComponent,
    RowTextComponent,
    AsyncStateComponent,
    ButtonComponent,
    EmptyStateComponent,
    FilterBarComponent,
    FilterBarSheetDirective,
    InstitutionAvatarComponent,
    InstitutionLogoPipe,
    ListItemRowComponent,
    ListSectionComponent,
    MerchantCategoryPipe,
    MoneyPipe,
    DecimalPipe,
    SkeletonComponent,
    TransactionAmountClassPipe,
    TransactionAmountPipe,
    TransactionDetailComponent,
    TransactionFilterSheetComponent,
  ],
  templateUrl: './transaction-ledger.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  schemas: [CUSTOM_ELEMENTS_SCHEMA],
  host: {class: 'block md:h-full'},
  providers: [TransactionLedgerStore],
})
export class TransactionLedgerComponent {
  private readonly categoryStore = inject(CategoryStore);
  private readonly router = inject(Router);
  private readonly connectivity = inject(ConnectivityService);

  public readonly store = inject(TransactionLedgerStore);
  /** From 1280px the pane beside the list holds the categories, so the lead leaves them to it. */
  public readonly wide = inject(ViewportService).wide;
  /** This month so far and the two whole months before it. */
  public readonly monthChips = LedgerPeriodUtils.monthChips();
  /** The row whose detail is open: in the pane beside the list from xl, in the drawer below it. */
  public readonly selected = signal<GlobalTransactionDto | null>(null);
  public readonly detailOpen = signal(false);
  /** The chosen row as the list holds it now, so a category change shows in the open detail. */
  public readonly selectedRow = computed(() => {
    const chosen = this.selected();
    return this.store.transactions().find(t => t.transactionId === chosen?.transactionId) ?? chosen;
  });
  /** The open detail's merchant line counts from the oldest month chip, or the row's month if older. */
  public readonly merchantSpendRequest = computed(() => {
    const tx = this.selected();
    return this.detailOpen() && tx
      ? {
          transactionId: tx.transactionId,
          from: LedgerPeriodUtils.merchantSince(tx.postedDate ?? tx.date),
        }
      : null;
  });
  /** Where Change category may file the open row: the other categories of its group. */
  public readonly categoryChoices = computed(() => {
    const tx = this.selectedRow();
    return tx
      ? CategoryChangeUtils.choices(this.categoryStore.categories(), tx.merchantCategory)
      : [];
  });
  /** The merchant line read for the open row; null while it loads or for another row. */
  public readonly merchantSpend = computed(() => {
    const line = this.store.merchantSpend();
    return line && line.transactionId === this.selected()?.transactionId ? line.spend : null;
  });
  public readonly breakdownRoute = AppRoute.FlowBreakdown;
  /**
   * The breakdown of the window the pane names, as the dashboard's links send it: an open start is
   * the whole history (`to` alone), an open end is today. `months` is the closed months its
   * transfer pairing reads.
   */
  public readonly breakdownParams = computed(() => {
    const now = new Date();
    const from = this.store.from();
    const to = this.store.to() ?? DateUtils.isoDateUtc(now);
    if (!from) {
      return {to, months: DashboardRangeUtils.months('all', now)};
    }
    const start = new Date(from);
    const months =
      (now.getUTCFullYear() - start.getUTCFullYear()) * MONTHS_PER_YEAR +
      now.getUTCMonth() -
      start.getUTCMonth();
    return {from, to, months: Math.max(months, 1)};
  });
  public readonly skeletonSections = Array.from({length: SKELETON_SECTIONS});
  public readonly skeletonRowsPerSection = SKELETON_ROWS_PER_SECTION;
  public readonly showDelay = ASYNC_STATE_SHOW_DELAY_MS;
  public readonly minDisplay = ASYNC_STATE_MIN_DISPLAY_MS;

  /**
   * The search box: typing writes it, and it follows the store whenever the store's search changes
   * (a debounced write, or back/forward to a different `q`).
   */
  public readonly query = linkedSignal(() => this.store.search());

  public readonly view = computed(() =>
    AsyncViewUtils.resolve({
      isLoading: this.store.isLoading(),
      hasData: this.store.transactions().length > 0,
      errorMessage: this.store.errorMessage(),
      offline: this.connectivity.offline(),
      lastSyncedAt: this.store.lastSyncedAt(),
      // A revisit repaints the last visit's rows at once and revalidates them undimmed; a reload
      // on this visit (a filter change, a retry) keeps the rows dimmed until the new page lands.
      keepContent: !this.store.revalidating(),
    })
  );

  /** The quick period whose bounds equal the date filter; "All time" when there is none, any other range selects nothing. */
  public readonly activePeriod = computed(() =>
    LedgerPeriodUtils.match(this.store.from(), this.store.to())
  );

  /** The month chip whose days equal the date filter, or null. */
  public readonly activeMonth = computed(
    () =>
      this.monthChips.find(
        chip => chip.from === this.store.from() && chip.to === this.store.to()
      ) ?? null
  );

  /** Names the period the summary's outflow covers, so it never claims "this month" for another range. */
  public readonly outflowPeriodPhrase = computed(() => {
    const month = this.activeMonth();
    if (month) {
      return month.phrase;
    }
    const period = this.activePeriod();
    if (period) {
      return LEDGER_PERIOD_OUTFLOW_PHRASES[period];
    }
    return this.activeDateRangeLabel()
      ? LEDGER_CUSTOM_RANGE_OUTFLOW_PHRASE
      : LEDGER_ALL_TIME_OUTFLOW_PHRASE;
  });

  public readonly activeDateRangeLabel = computed(() => {
    const from = this.store.from();
    const to = this.store.to();
    if (!from && !to) {
      return null;
    }
    return from && to ? `${from} – ${to}` : from ? `from ${from}` : `until ${to}`;
  });

  /** Filters the sheet edits, as they stand in the store (synced from the URL). */
  public readonly activeSelection = computed<TransactionFilterSelection>(() => ({
    from: this.store.from(),
    to: this.store.to(),
    type: this.store.transactionType(),
    categories: this.store.categories(),
    accountId: this.store.accountId(),
  }));

  public readonly appliedFilters = computed<AppliedTransactionFilter[]>(() => {
    const filters: AppliedTransactionFilter[] = [];
    const range = this.activeDateRangeLabel();
    if (range) {
      const period = LEDGER_PERIODS.find(p => p.id === this.activePeriod());
      filters.push({
        id: 'date-range',
        label: period ? `Period: ${period.label}` : `Dates: ${range}`,
        remove: () => this.clearDateRange(),
      });
    }
    const type = this.store.transactionType();
    if (type) {
      filters.push({
        id: 'type',
        label: `Type: ${type === 'credit' ? 'In' : 'Out'}`,
        remove: () => this.selectType(null),
      });
    }
    for (const key of this.store.categories()) {
      const label = this.categoryLabel(key);
      filters.push({
        id: `category-${key}`,
        label: `Category: ${label}`,
        remove: () => this.removeCategory(key),
      });
    }
    const accountId = this.store.accountId();
    const account = accountId ? this.store.accounts().find(a => a.accountId === accountId) : null;
    if (account) {
      filters.push({
        id: 'account',
        label: `Account: ${account.label}`,
        remove: () => this.applySelection({...this.activeSelection(), accountId: null}),
      });
    }
    return filters;
  });

  /**
   * The filters the chips above the list do not already show: a month chip shows its dates and the
   * Out / In chips the type, so neither is said a second time under the search.
   */
  public readonly sheetFilters = computed(() =>
    this.appliedFilters().filter(
      f => f.id !== 'type' && !(f.id === 'date-range' && this.activeMonth())
    )
  );

  /** Badge on the filter button: one per filter the chips do not show. */
  public readonly activeFilterCount = computed(() => this.sheetFilters().length);

  /**
   * The lead's bar: the largest categories in their fixed colours, the rest as one segment. The
   * amounts are the summary's own, so the segments add up to the outflow above them.
   */
  public readonly categorySegments = computed(() => {
    const categories = this.store.categorySpend() ?? [];
    const lead = categories.slice(0, LEAD_CATEGORIES).map(c => ({
      label: this.categoryLabel(c.category),
      value: c.amount,
      color: ChartColorUtils.css(CategoryColourUtils.of(c.category)),
    }));
    const rest = categories.slice(LEAD_CATEGORIES).reduce((sum, c) => sum + c.amount, 0);
    return rest > 0
      ? [...lead, {label: 'Other categories', value: rest, color: OTHER_CATEGORIES_COLOUR}]
      : lead;
  });

  /** Names the account and period in play so an empty list says what it is empty of. */
  public readonly emptyTitle = computed(() => {
    const accountId = this.store.accountId();
    const account = accountId && this.store.accounts().find(a => a.accountId === accountId)?.label;
    const period = this.activePeriod();
    const range = this.activeDateRangeLabel();
    const bounded = this.store.from() && this.store.to();
    const when = period
      ? `for ${LEDGER_PERIOD_EMPTY_PHRASES[period]}`
      : range
        ? `${bounded ? 'for ' : ''}${range}`
        : '';
    return ['No transactions', account ? `on ${account}` : '', when].filter(Boolean).join(' ');
  });

  /** Only a quick period narrower than 3M can be widened to it; a custom range or 3M itself needs clearing. */
  public readonly canWidenPeriod = computed(() => {
    const period = this.activePeriod();
    return period !== null && period !== '3m';
  });

  public readonly dayGroups = computed(() =>
    TransactionGroupUtils.groupByDay(this.store.transactions())
  );

  constructor() {
    this.store.applySearch(this.query);
    this.store.watchMerchantSpend(this.merchantSpendRequest);
  }

  /** A category's name as the owner's category list names it, else its key in words. */
  private categoryLabel(key: string): string {
    return this.categoryStore.labelMap()[key] ?? MerchantCategoryUtils.format(key);
  }

  /** An outgoing row the outflow leaves out: a move between the owner's own accounts, routing or investing. */
  public notSpending(tx: GlobalTransactionDto): boolean {
    return tx.transactionType === 'debit' && this.store.notSpendingIds().has(tx.transactionId);
  }

  /** The row's fact line: where it happened, its category, and what the figures make of it. */
  public rowFacts(tx: GlobalTransactionDto): Nullable<string>[] {
    return [
      tx.bankName,
      tx.merchantCategory ? this.categoryLabel(tx.merchantCategory) : null,
      this.notSpending(tx) ? 'Not spending' : null,
      tx.isPending ? 'Pending' : null,
    ];
  }

  public changeCategory(tx: GlobalTransactionDto, category: string): void {
    this.store.changeCategory({transactionId: tx.transactionId, category});
  }

  /** A chosen month chip narrows the list to its days; choosing it again shows all time. */
  public selectMonth(chip: LedgerMonthChip): void {
    const chosen = this.activeMonth() === chip;
    this.applySelection({
      ...this.activeSelection(),
      from: chosen ? null : chip.from,
      to: chosen ? null : chip.to,
    });
  }

  /** Out or In narrows the list to that direction; choosing it again shows both. */
  public toggleType(type: TransactionType): void {
    this.selectType(this.store.transactionType() === type ? null : type);
  }

  public select(tx: GlobalTransactionDto): void {
    this.selected.set(tx);
    this.detailOpen.set(true);
  }

  /** ArrowDown and ArrowUp in the list move the selection one row, through the days in view. */
  public step(direction: 1 | -1): void {
    const rows = this.dayGroups().flatMap(group => group.items);
    const current = rows.findIndex(row => row.transactionId === this.selected()?.transactionId);
    const next = rows[Math.min(rows.length - 1, Math.max(0, current + direction))];
    if (next) {
      this.select(next);
    }
  }

  /** An applied-filter chip was dismissed: drop that one filter. */
  public removeFilter(id: string): void {
    this.appliedFilters()
      .find(f => f.id === id)
      ?.remove();
  }

  public clearFilters(): void {
    this.applySelection(EMPTY_TRANSACTION_FILTER);
  }

  /** The empty state's way out: drops the search too, which the filter sheet does not own. */
  public clearAllFilters(): void {
    void this.router.navigate([], {
      queryParams: {account: null, q: null, from: null, to: null, type: null, category: null},
      queryParamsHandling: 'merge',
    });
  }

  public removeCategory(key: string): void {
    this.applySelection({
      ...this.activeSelection(),
      categories: this.store.categories().filter(c => c !== key),
    });
  }

  public selectPeriod(period: LedgerPeriod): void {
    void this.router.navigate([], {
      queryParams: LedgerPeriodUtils.dates(period),
      queryParamsHandling: 'merge',
    });
  }

  public clearDateRange(): void {
    this.applySelection({...this.activeSelection(), from: null, to: null});
  }

  public selectType(type: Nullable<TransactionType>): void {
    this.applySelection({...this.activeSelection(), type});
  }

  /** Writes the sheet filters to the URL; the search param is left as it is. */
  public applySelection(selection: TransactionFilterSelection): void {
    void this.router.navigate([], {
      queryParams: {
        from: selection.from,
        to: selection.to,
        type: selection.type,
        category: selection.categories.length > 0 ? selection.categories : null,
        account: selection.accountId,
      },
      queryParamsHandling: 'merge',
    });
  }
}
