import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  Injector,
  OnInit,
  signal,
  untracked,
  ViewContainerRef,
} from '@angular/core';
import {toObservable} from '@angular/core/rxjs-interop';
import {ActivatedRoute, Router, RouterLink} from '@angular/router';
import {
  AlertComponent,
  AllocationBarComponent,
  AsyncStateComponent,
  ButtonComponent,
  CardComponent,
  CmnDialogService,
  DisclosureRowComponent,
  EmptyStateComponent,
  IconComponent,
  InstitutionAvatarComponent,
  ListItemRowComponent,
  ListSectionComponent,
  MenuComponent,
  type MenuItem,
  type Nullable,
  PageComponent,
  PageScrollComponent,
  SkeletonComponent,
  ToastService,
} from '@lifekit-hq/ui';
import {type GrowthSleeve} from '@shared/models/brokerage-growth/brokerage-growth.model';
import {filter, map, pairwise, take} from 'rxjs';

import {HeadlineBadgeComponent} from '../../../../shared/components/headline-badge/headline-badge.component';
import {RowTextComponent} from '../../../../shared/components/row-text/row-text.component';
import {DisclosureToggleDirective} from '../../../../shared/directives/disclosure-toggle.directive';
import {ScrollIntoViewDirective} from '../../../../shared/directives/scroll-into-view.directive';
import {AppRoute} from '../../../../shared/enums/app-route/app-route.enum';
import {type Institution} from '../../../../shared/models/wealth/wealth.model';
import {InstitutionLogoPipe} from '../../../../shared/pipes/institution-logo.pipe';
import {MoneyPipe} from '../../../../shared/pipes/money.pipe';
import {SyncStatusVariantPipe} from '../../../../shared/pipes/sync-status-variant.pipe';
import {ConnectivityService} from '../../../../shared/services/connectivity.service';
import {ViewportService} from '../../../../shared/services/viewport.service';
import {AsyncViewUtils} from '../../../../shared/utils/async-view.utils';
import {BrokerageGrowthComponent} from '../../../holdings/components/brokerage-growth/brokerage-growth.component';
import {GROWTH_SLEEVE_COPY} from '../../../holdings/constants/brokerage-growth/brokerage-growth.constants';
import {HoldingsStore} from '../../../holdings/store/holdings.store';
import {ConnectModalComponent} from '../../components/connect-modal/connect-modal.component';
import {ConnectionDetailsDialogComponent} from '../../components/connection-details-dialog/connection-details-dialog.component';
import {DisconnectDialogComponent} from '../../components/disconnect-dialog/disconnect-dialog.component';
import {InstitutionDetailComponent} from '../../components/institution-detail/institution-detail.component';
import {RemoveClosedAccountDialogComponent} from '../../components/remove-closed-account-dialog/remove-closed-account-dialog.component';
import {
  CLOSED_ACCOUNTS_KEY,
  GROWTH_KEY_PREFIX,
} from '../../constants/accounts-disclosure/accounts-disclosure.constants';
import {
  CLOSED_ACCOUNT_MENU,
  CLOSED_REPLACED_ACCOUNT_MENU,
  MENU_ACTION_DETAILS,
  MENU_ACTION_DISCONNECT,
  MENU_ACTION_RECONNECT,
  MENU_ACTION_REMOVE,
  MENU_ACTION_REOPEN,
  RECONNECT_TARGET,
} from '../../constants/accounts-menu/accounts-menu.constants';
import {BANK_LINK_RETURN_KEYS} from '../../constants/bank-link/bank-link.constants';
import {type ClosedAccountRow} from '../../models/account-lifecycle/account-lifecycle.model';
import {type BankAccount} from '../../models/bank-account/bank-account.model';
import {type ConnectionDetailsDialogData} from '../../models/connection-details/connection-details.model';
import {type ListedInstitution} from '../../models/listed-institution/listed-institution.model';
import {AccountsStore} from '../../store/accounts/accounts.store';
import {ConnectStore} from '../../store/connect/connect.store';
import {SyncStreaksStore} from '../../store/sync-streaks/sync-streaks.store';
import {AccountsDisclosureUtils} from '../../utils/accounts-disclosure.utils';
import {BankLinkReturnUtils} from '../../utils/bank-link-return.utils';
import {ConnectionDetailsUtils} from '../../utils/connection-details.utils';
import {InstitutionNavUtils} from '../../utils/institution-nav.utils';
import {SyncHealthUtils} from '../../utils/sync-health.utils';
import {SyncStreakUtils} from '../../utils/sync-streak.utils';

const SKELETON_SECTIONS = 2;
/** The legend lines of the net-worth card's skeleton: one per category of a typical book. */
const SKELETON_LEGEND_ROWS = 3;

@Component({
  selector: 'fns-accounts-list',
  imports: [
    AllocationBarComponent,
    AlertComponent,
    AsyncStateComponent,
    BrokerageGrowthComponent,
    ButtonComponent,
    CardComponent,
    DisclosureRowComponent,
    DisclosureToggleDirective,
    EmptyStateComponent,
    HeadlineBadgeComponent,
    IconComponent,
    InstitutionAvatarComponent,
    InstitutionDetailComponent,
    InstitutionLogoPipe,
    ListItemRowComponent,
    ListSectionComponent,
    MenuComponent,
    MoneyPipe,
    PageComponent,
    PageScrollComponent,
    RouterLink,
    RowTextComponent,
    ScrollIntoViewDirective,
    SkeletonComponent,
    SyncStatusVariantPipe,
  ],
  templateUrl: './accounts-list.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'flex min-h-0 flex-1 flex-col md:h-full'},
  providers: [HoldingsStore, SyncStreaksStore],
})
export class AccountsListComponent implements OnInit {
  private readonly injector = inject(Injector);
  private readonly dialog = inject(CmnDialogService);
  private readonly viewContainerRef = inject(ViewContainerRef);
  private readonly connectStore = inject(ConnectStore);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly connectivity = inject(ConnectivityService);
  private readonly toast = inject(ToastService);
  private readonly streaks = inject(SyncStreaksStore);
  /** A provider whose detail opens once its row has loaded: a `?provider=` link's, or a `?reconnect=` one's. */
  private readonly pendingProvider = signal<Nullable<string>>(
    this.route.snapshot.queryParamMap.get('provider')
  );

  public readonly store = inject(AccountsStore);
  public readonly viewport = inject(ViewportService);
  public readonly holdings = inject(HoldingsStore);
  /** The `?provider=` a link named: that institution's detail opens and its row scrolls into view. */
  public readonly deepLinkProvider = this.route.snapshot.queryParamMap.get('provider');
  public readonly skeletonLegendRows = Array.from({length: SKELETON_LEGEND_ROWS});
  public readonly skeletonSections = SKELETON_SECTIONS;
  /** Every institution in list order, so the arrow keys step through the sections as they read. */
  public readonly listed = computed<ListedInstitution[]>(() =>
    this.store
      .categorySections()
      .flatMap(section => section.summary.institutions.map(institution => ({institution, section})))
  );
  /** The open institution by key, so a reload that brings a new summary keeps the same one open. */
  public readonly selectedKey = signal<Nullable<string>>(null);
  public readonly selected = computed(
    () => this.listed().find(item => this.key(item.institution) === this.selectedKey()) ?? null
  );
  public readonly detailOpen = signal(false);
  /** The pane while no row is chosen: how long each connection has synced without the owner. */
  public readonly unattended = computed(() =>
    this.listed().flatMap(({institution}) => {
      const streak = SyncStreakUtils.forInstitution(institution, this.streaks.streaks());
      return streak ? [{institution, label: SyncStreakUtils.label(streak)}] : [];
    })
  );
  public readonly view = computed(() =>
    AsyncViewUtils.resolve({
      isLoading: this.store.isLoading(),
      hasData: this.store.summary() !== null,
      errorMessage: this.store.errorMessage(),
      offline: this.connectivity.offline(),
      lastSyncedAt: this.store.lastSyncedAt(),
    })
  );
  /** Where the money is, as the bar draws it: held balances only, since a share cannot be negative. */
  public readonly allocationSegments = computed(() =>
    this.store
      .netWorthBreakdown()
      .filter(row => row.value > 0)
      .map(({label, value, color}) => ({label, value, color}))
  );
  /** A category that owes more than it holds still counts toward net worth; the bar cannot draw it, so it is named under the bar. */
  public readonly belowZero = computed(() =>
    this.store.netWorthBreakdown().filter(row => row.value < 0)
  );
  public readonly transactionsRoute = AppRoute.Transactions;
  public readonly closedAccountsKey = CLOSED_ACCOUNTS_KEY;
  /** Closed unless this device opened it: the section is a record, not something to read on every visit. */
  public readonly closedOpen = computed(
    () => this.store.institutionOpen()[CLOSED_ACCOUNTS_KEY] ?? false
  );

  public readonly growthCopy = GROWTH_SLEEVE_COPY;

  constructor() {
    // A link names a provider before the list has loaded: its detail opens once its row is there.
    effect(() => {
      const provider = this.pendingProvider();
      const match = provider
        ? this.listed().find(item => item.institution.provider === provider)
        : undefined;
      if (match) {
        untracked(() => {
          this.pendingProvider.set(null);
          this.select(match.institution);
        });
      }
    });
  }

  public ngOnInit(): void {
    const params = this.route.snapshot.queryParamMap;
    const bankLink = BankLinkReturnUtils.fromQuery(params);
    const connectError = params.get('connectError');
    const reconnect = params.get('reconnect');

    // A summary reload (connect, reconnect, Retry, pull to refresh) reloads the positions feed and the
    // sync streaks too, so an institution's total, its feed-backed rows and its unattended days stay in
    // step. The first summary load is skipped: each store makes its own first load.
    const summaryReloads$ = toObservable(this.store.lastSyncedAt, {injector: this.injector}).pipe(
      pairwise(),
      filter(([previous]) => previous !== null),
      map(() => undefined)
    );
    this.holdings.loadPositions(summaryReloads$);
    this.streaks.load(summaryReloads$);

    if (bankLink) {
      // The bank sent the person back here, maybe in another browser than the one that pressed Connect:
      // this signed-in session finishes the link, and the API checks that this person started it.
      this.clearConnectQueryParams();
      this.store.finishBankLink(bankLink);
    } else if (connectError) {
      this.toast.show(`Connection failed: ${connectError}`, 'error');
      this.clearConnectQueryParams();
    } else if (reconnect) {
      // A reconnect link (a confirmed credential loss's alert) opens the provider's own reconnect flow
      // where it has one; any other provider's detail opens, which says what stopped.
      this.clearConnectQueryParams();
      if (this.canReconnect({provider: reconnect})) {
        this.reconnect({provider: reconnect});
      } else {
        this.pendingProvider.set(reconnect);
      }
    }
  }

  /** A sleeve's performance panel, closed unless this device opened it. */
  public growthOpen(sleeve: GrowthSleeve): boolean {
    return this.store.institutionOpen()[this.growthKey(sleeve)] ?? false;
  }

  public growthKey(sleeve: GrowthSleeve): string {
    return `${GROWTH_KEY_PREFIX}${sleeve}`;
  }

  public key(institution: Institution): string {
    return AccountsDisclosureUtils.key(institution);
  }

  public select(institution: Institution): void {
    this.selectedKey.set(this.key(institution));
    this.detailOpen.set(true);
  }

  /** ArrowDown and ArrowUp move the open institution one row, across sections, and stop at either end. */
  public step(direction: number): void {
    const rows = this.listed();
    const current = rows.findIndex(item => this.key(item.institution) === this.selectedKey());
    const next = rows[Math.min(rows.length - 1, Math.max(0, current + direction))];
    if (next) {
      this.select(next.institution);
    }
  }

  /**
   * The row's facts, the same for every category: what it holds ("3 accounts", "14 positions", "$3,008
   * cash"), then the sync state in words. A stopped one leaves the sync state to its warning line.
   */
  public facts(institution: Institution, noun: string): Nullable<string>[] {
    const holds = InstitutionNavUtils.facts(institution, noun, this.store.baseCurrency());
    if (SyncHealthUtils.stopped(institution.syncStatus)) {
      return holds;
    }
    return [
      ...holds,
      SyncHealthUtils.note(institution) ?? SyncHealthUtils.healthyNote(institution),
    ];
  }

  /** "Stopped 2d ago" on a stopped connection's row; its detail says why and offers Reconnect. */
  public warning(institution: Institution): Nullable<string> {
    return SyncHealthUtils.stopped(institution.syncStatus)
      ? SyncHealthUtils.stoppedLine(institution)
      : null;
  }

  /** The avatar dot's accessible name: the sync note, or when it last synced for a healthy row. */
  public statusLabel(institution: Institution): string {
    return SyncHealthUtils.statusLabel(institution);
  }

  public connectAccount(): void {
    this.connectStore.openModal();
    this.dialog.open(ConnectModalComponent, {
      title: 'Connect account',
      size: 'md',
      phone: 'full-screen',
      viewContainerRef: this.viewContainerRef,
    });
  }

  public reconnect(institution: Pick<Institution, 'provider'>): void {
    const target = RECONNECT_TARGET[institution.provider];
    if (!target) {
      return;
    }
    this.connectStore.openModal();
    this.connectStore.selectPickedProvider(target.slug);
    this.dialog.open(ConnectModalComponent, {
      title: target.title,
      size: 'md',
      phone: 'full-screen',
      viewContainerRef: this.viewContainerRef,
    });
  }

  private clearConnectQueryParams(): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: {
        ...Object.fromEntries(BANK_LINK_RETURN_KEYS.map(key => [key, null])),
        connectError: null,
        reconnect: null,
      },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  }

  public disconnect(account: Pick<BankAccount, 'accountId' | 'bankName' | 'provider'>): void {
    const ref = this.dialog.open<boolean>(DisconnectDialogComponent, {
      title: `Disconnect ${account.bankName}`,
      size: 'sm',
      phone: 'action-sheet',
      viewContainerRef: this.viewContainerRef,
      data: {providerName: account.bankName},
    });
    ref
      .afterClosed()
      .pipe(take(1))
      .subscribe(confirmed => {
        if (confirmed !== true) {
          return;
        }
        if (account.provider === 'monobank') {
          this.store.disconnectMonobank();
          return;
        }
        this.store.disconnectAccount(account.accountId);
      });
  }

  public canReconnect(institution: Pick<Institution, 'provider'>): boolean {
    return institution.provider in RECONNECT_TARGET;
  }

  public onInstitutionAction(institution: Institution, action: string): void {
    if (action === MENU_ACTION_DETAILS) {
      this.showInstitutionDetails(institution);
    } else if (action === MENU_ACTION_RECONNECT) {
      this.reconnect(institution);
    } else if (action === MENU_ACTION_DISCONNECT) {
      this.disconnectInstitution(institution);
    }
  }

  public closedAccountMenu(row: ClosedAccountRow): MenuItem[] {
    return row.reopenable ? CLOSED_ACCOUNT_MENU : CLOSED_REPLACED_ACCOUNT_MENU;
  }

  public onClosedAccountAction(row: ClosedAccountRow, action: string): void {
    if (action === MENU_ACTION_DETAILS) {
      this.showClosedAccountDetails(row);
    } else if (action === MENU_ACTION_REOPEN) {
      this.store.reopenAccount(row.accountId);
    } else if (action === MENU_ACTION_REMOVE) {
      this.removeClosed(row);
    }
  }

  public showInstitutionDetails(institution: Institution): void {
    this.openDetails(
      institution.name,
      ConnectionDetailsUtils.institutionRows(institution, this.store.allAccounts())
    );
  }

  public showClosedAccountDetails(row: ClosedAccountRow): void {
    const accounts = this.store.allAccounts();
    const account = accounts.find(candidate => candidate.accountId === row.accountId);
    if (!account) {
      return;
    }
    this.openDetails(
      `${row.bankName} •••• ${row.last4}`,
      ConnectionDetailsUtils.closedAccountRows(
        account,
        new Map(accounts.map(candidate => [candidate.accountId, candidate]))
      )
    );
  }

  private openDetails(title: string, rows: ConnectionDetailsDialogData['rows']): void {
    const data: ConnectionDetailsDialogData = {rows};
    this.dialog.open(ConnectionDetailsDialogComponent, {
      title,
      size: 'sm',
      phone: 'action-sheet',
      viewContainerRef: this.viewContainerRef,
      data,
    });
  }

  public removeClosed(row: ClosedAccountRow): void {
    const ref = this.dialog.open<boolean>(RemoveClosedAccountDialogComponent, {
      title: `Remove ${row.bankName} •••• ${row.last4}`,
      size: 'sm',
      viewContainerRef: this.viewContainerRef,
      data: {accountLabel: `${row.bankName} •••• ${row.last4}`},
    });
    ref
      .afterClosed()
      .pipe(take(1))
      .subscribe(confirmed => {
        if (confirmed === true) {
          this.store.disconnectAccount(row.accountId);
        }
      });
  }

  public disconnectInstitution(institution: Institution): void {
    const ref = this.dialog.open<boolean>(DisconnectDialogComponent, {
      title: `Disconnect ${institution.name}`,
      size: 'sm',
      phone: 'action-sheet',
      viewContainerRef: this.viewContainerRef,
      data: {providerName: institution.name},
    });
    ref
      .afterClosed()
      .pipe(take(1))
      .subscribe(confirmed => {
        if (confirmed !== true) {
          return;
        }
        if (institution.provider === 'ibkr') {
          this.store.disconnectIBKR();
          return;
        }
        if (institution.provider === 'inzhur') {
          this.store.disconnectInzhur();
          return;
        }
        if (institution.provider === 'binance') {
          this.store.disconnectBinance();
          return;
        }
        if (institution.provider === 'revolut_x') {
          this.store.disconnectRevolutX();
          return;
        }
        this.store.disconnectInstitution({
          provider: institution.provider,
          institutionId: institution.institutionId,
        });
      });
  }
}
