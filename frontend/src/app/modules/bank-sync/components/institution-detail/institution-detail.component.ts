import {DecimalPipe, NgTemplateOutlet} from '@angular/common';
import {ChangeDetectionStrategy, Component, computed, inject, input, output} from '@angular/core';
import {RouterLink} from '@angular/router';
import {
  AlertComponent,
  ButtonComponent,
  DisclosureRowComponent,
  IconComponent,
  InstitutionAvatarComponent,
  MenuComponent,
  type MenuItem,
  type Nullable,
} from '@lifekit-hq/ui';

import {VerdictChipComponent} from '../../../../shared/components/verdict-chip/verdict-chip.component';
import {
  GAIN_TEXT_CLASS,
  LOSS_TEXT_CLASS,
} from '../../../../shared/constants/chart-colour/chart-colour.constants';
import {DisclosureToggleDirective} from '../../../../shared/directives/disclosure-toggle.directive';
import {AppRoute} from '../../../../shared/enums/app-route/app-route.enum';
import {
  type AccountBalanceItem,
  type AccountCategory,
  type Institution,
  type SideFeed,
} from '../../../../shared/models/wealth/wealth.model';
import {AssetLogoPipe} from '../../../../shared/pipes/asset-logo.pipe';
import {InstitutionLogoPipe} from '../../../../shared/pipes/institution-logo.pipe';
import {MoneyPipe} from '../../../../shared/pipes/money.pipe';
import {SyncStatusLabelPipe} from '../../../../shared/pipes/sync-status-label.pipe';
import {SyncStatusVariantPipe} from '../../../../shared/pipes/sync-status-variant.pipe';
import {UnitPricePipe} from '../../../../shared/pipes/unit-price.pipe';
import {MoneyUtils} from '../../../../shared/utils/money.utils';
import {type PositionRow} from '../../../holdings/store/holdings.computed';
import {HoldingsStore} from '../../../holdings/store/holdings.store';
import {
  DISCONNECT_ONLY_MENU,
  RECONNECT_MENU,
  RECONNECT_TARGET,
} from '../../constants/accounts-menu/accounts-menu.constants';
import {type InstitutionStreak} from '../../models/sync-streak/sync-streak.model';
import {AccountBalancePipe} from '../../pipes/account-balance.pipe';
import {PositionQuantityPipe} from '../../pipes/position-quantity.pipe';
import {PositionValuePipe} from '../../pipes/position-value.pipe';
import {AccountsStore} from '../../store/accounts/accounts.store';
import {SyncStreaksStore} from '../../store/sync-streaks/sync-streaks.store';
import {AccountsDisclosureUtils} from '../../utils/accounts-disclosure.utils';
import {InstitutionNavUtils} from '../../utils/institution-nav.utils';
import {SyncHealthUtils} from '../../utils/sync-health.utils';
import {SyncStreakUtils} from '../../utils/sync-streak.utils';

/** The holdings feed values every position in USD. */
const FEED_CURRENCY = 'USD';

/**
 * One institution on Accounts, opened from its row: in the pane beside the list from 1280px and in the
 * sheet below it. The page owns the dialogs, so Reconnect and the menu's actions go out as outputs.
 */
@Component({
  selector: 'fns-institution-detail',
  imports: [
    AccountBalancePipe,
    AlertComponent,
    AssetLogoPipe,
    ButtonComponent,
    DecimalPipe,
    DisclosureRowComponent,
    DisclosureToggleDirective,
    IconComponent,
    InstitutionAvatarComponent,
    InstitutionLogoPipe,
    MenuComponent,
    MoneyPipe,
    NgTemplateOutlet,
    PositionQuantityPipe,
    PositionValuePipe,
    RouterLink,
    SyncStatusLabelPipe,
    SyncStatusVariantPipe,
    UnitPricePipe,
    VerdictChipComponent,
  ],
  templateUrl: './institution-detail.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'block'},
})
export class InstitutionDetailComponent {
  private readonly streaks = inject(SyncStreaksStore);
  private readonly holdings = inject(HoldingsStore);
  /** Providers listed by exactly one institution: only those can take their positions from the holdings feed. */
  private readonly singleInstitutionProviders = computed(() => {
    const counts = new Map<string, number>();
    for (const section of this.store.categorySections()) {
      for (const institution of section.summary.institutions) {
        counts.set(institution.provider, (counts.get(institution.provider) ?? 0) + 1);
      }
    }
    return new Set([...counts].filter(([, count]) => count === 1).map(([provider]) => provider));
  });

  public readonly store = inject(AccountsStore);
  public readonly institution = input.required<Institution>();
  public readonly category = input.required<AccountCategory>();
  /** What one row inside the institution is called ("account", "position"). */
  public readonly rowNoun = input.required<string>();

  /** Reconnect this institution, or one of its side feeds, through the page's connect flow. */
  public readonly reconnect = output<Pick<Institution, 'provider'>>();
  /** A menu item the owner chose: details, reconnect or disconnect. */
  public readonly action = output<string>();

  public readonly reconnectTargets = RECONNECT_TARGET;
  public readonly transactionsRoute = AppRoute.Transactions;
  public readonly assetDossierRoute = AppRoute.AssetDossier;
  public readonly pnlPositiveClass = GAIN_TEXT_CLASS;
  public readonly pnlNegativeClass = LOSS_TEXT_CLASS;

  public readonly holds = computed(() =>
    InstitutionNavUtils.facts(this.institution(), this.rowNoun(), this.store.baseCurrency())
  );
  public readonly stopped = computed(() => SyncHealthUtils.stopped(this.institution().syncStatus));
  /** When it stopped and what that means, under the problem's title. */
  public readonly problem = computed(
    () =>
      `${SyncHealthUtils.stoppedLine(this.institution())}. ${SyncHealthUtils.stoppedReason(this.institution())}`
  );
  /** Only a refused credential is the owner's to fix, and only a provider with a connect flow can take it here. */
  public readonly reconnectable = computed(
    () =>
      SyncHealthUtils.needsReconnect(this.institution().syncStatus) &&
      this.institution().provider in RECONNECT_TARGET
  );
  public readonly statusLabel = computed(() => SyncHealthUtils.statusLabel(this.institution()));
  public readonly streak = computed(() =>
    SyncStreakUtils.forInstitution(this.institution(), this.streaks.streaks())
  );
  public readonly menu = computed<MenuItem[]>(() =>
    this.institution().provider in RECONNECT_TARGET ? RECONNECT_MENU : DISCONNECT_ONLY_MENU
  );
  public readonly hiddenKey = computed(
    () => `${AccountsDisclosureUtils.key(this.institution())}:hidden`
  );
  /** The "N hidden" row starts closed and stays as the owner left it on this device. */
  public readonly hiddenOpen = computed(
    () => this.store.institutionOpen()[this.hiddenKey()] ?? false
  );
  /** Both figures come from the API: the total is signed like the institution's own and already inside it. */
  public readonly hiddenLabel = computed(() => {
    const institution = this.institution();
    const total = MoneyUtils.format(institution.hiddenTotal ?? 0, this.store.baseCurrency());
    return `${institution.hiddenCount} hidden · ${total}`;
  });

  public streakLabel(streak: InstitutionStreak): string {
    return SyncStreakUtils.label(streak);
  }

  /**
   * The holdings feed's rows for a broker or exchange, with P&L and today's move; null while the feed has
   * nothing for it (not loaded, failed, shared by several institutions, or a base currency other than USD, which
   * the USD feed cannot add up to), when the summary's rows stand in.
   */
  public holdingRows(institution: Institution): Nullable<PositionRow[]> {
    if (
      this.store.baseCurrency() !== FEED_CURRENCY ||
      !this.singleInstitutionProviders().has(institution.provider)
    ) {
      return null;
    }
    return this.holdings.positionsByProvider()[institution.provider] ?? null;
  }

  /** Whether any of a card's rows belongs to the visible (`hidden` false) or the hidden list. */
  public hasRows(accounts: AccountBalanceItem[], hidden: boolean): boolean {
    return accounts.some(account => !!account.hiddenReason === hidden);
  }

  /** What is wrong with a side feed, in words: it has no sync line of its own, so its health label is all there is. */
  public sideFeedProblem(feed: Pick<SideFeed, 'syncStatus'>): string {
    return feed.syncStatus === 'reconnect_needed'
      ? 'needs a new token; nothing from it is imported until then'
      : 'sync is failing and retrying.';
  }
}
