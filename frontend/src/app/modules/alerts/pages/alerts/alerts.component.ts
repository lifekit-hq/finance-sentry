import {
  ChangeDetectionStrategy,
  Component,
  computed,
  CUSTOM_ELEMENTS_SCHEMA,
  DestroyRef,
  inject,
  linkedSignal,
  signal,
} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {Router} from '@angular/router';
import {
  ASYNC_STATE_MIN_DISPLAY_MS,
  ASYNC_STATE_SHOW_DELAY_MS,
  AsyncStateComponent,
  CmnPageActionsService,
  EmptyStateComponent,
  type FilterBarChip,
  FilterBarComponent,
  FilterBarSheetDirective,
  IconComponent,
  ListItemRowComponent,
  ListSectionComponent,
  type LucideIconName,
  PageComponent,
  type PageKind,
  PageScrollComponent,
  RelativeTimePipe,
  SkeletonComponent,
  ToastService,
} from '@lifekit-hq/ui';
import {type Alert, type AlertType} from '@shared/models/alert/alert.model';
import {AlertDestinationUtils} from '@shared/utils/alert-destination.utils';
import {AlertTypeUtils} from '@shared/utils/alert-type.utils';
import {filter, fromEvent} from 'rxjs';

import {ALERTS_MARK_ALL_READ_ACTION} from '../../../../shared/constants/page-actions/page-actions.constants';
import {ConnectivityService} from '../../../../shared/services/connectivity.service';
import {ViewportService} from '../../../../shared/services/viewport.service';
import {AsyncViewUtils} from '../../../../shared/utils/async-view.utils';
import {AlertDetailComponent} from '../../components/alert-detail/alert-detail.component';
import {AlertFilterSheetComponent} from '../../components/alert-filter-sheet/alert-filter-sheet.component';
import {ALERT_FILTER_LABELS} from '../../constants/alert/alert-filter.constants';
import {AlertMessagePipe} from '../../pipes/alert-message.pipe';
import {AlertsStore} from '../../store/alerts/alerts.store';
import {AlertGroupUtils} from '../../utils/alert-group.utils';
import {DISMISS_SWIPE_ACTION} from './alerts.constants';

const SKELETON_SECTIONS = 2;
const SKELETON_ROWS_PER_SECTION = 3;
const ALERT_FILTER_CHIP_ID = 'filter';

@Component({
  selector: 'fns-alerts',
  imports: [
    PageComponent,
    PageScrollComponent,
    AlertDetailComponent,
    AlertMessagePipe,
    AlertFilterSheetComponent,
    AsyncStateComponent,
    EmptyStateComponent,
    FilterBarComponent,
    FilterBarSheetDirective,
    IconComponent,
    ListItemRowComponent,
    ListSectionComponent,
    RelativeTimePipe,
    SkeletonComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  schemas: [CUSTOM_ELEMENTS_SCHEMA],
  host: {class: 'block md:h-full'},
  templateUrl: './alerts.component.html',
})
export class AlertsComponent {
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  private readonly connectivity = inject(ConnectivityService);
  private readonly searching = computed(() => this.store.search().trim() !== '');

  public readonly store = inject(AlertsStore);
  public readonly viewport = inject(ViewportService);
  /** The alert whose detail is open: in the pane beside the list from xl, in the drawer or sheet below it. */
  public readonly selected = signal<Alert | null>(null);
  public readonly detailOpen = signal(false);
  public readonly dismissSwipe = DISMISS_SWIPE_ACTION;
  public readonly skeletonSections = Array.from({length: SKELETON_SECTIONS});
  public readonly skeletonRowsPerSection = SKELETON_ROWS_PER_SECTION;
  public readonly showDelay = ASYNC_STATE_SHOW_DELAY_MS;
  public readonly minDisplay = ASYNC_STATE_MIN_DISPLAY_MS;

  // A reload for a new filter or search keeps the previous rows on screen, dimmed, until the new
  // first page lands (`keepContent`); a failed reload drops them and shows the error in place.
  public readonly view = computed(() =>
    AsyncViewUtils.resolve({
      isLoading: this.store.isLoading(),
      hasData: this.store.alerts().length > 0,
      keepContent: true,
      errorMessage: this.store.errorMessage() ?? '',
      offline: this.connectivity.offline(),
      lastSyncedAt: null,
    })
  );

  /**
   * The pane stays only while an alert could fill it. A search or filter reloads the list, and the
   * list column is narrower beside the pane, so a reload keeps the layout on screen until its page
   * lands: otherwise the search box would change width under each keystroke of a search that
   * matches nothing. The page first renders while the store is still idle, before its first load
   * starts, so idle counts as pending: held as empty, it would keep a plain list through that load.
   */
  public readonly kind = linkedSignal<{pending: boolean; rows: number}, PageKind>({
    source: () => ({
      pending: this.store.status() === 'idle' || this.store.status() === 'loading',
      rows: this.store.alerts().length,
    }),
    computation: (now, previous) =>
      now.pending && previous ? previous.value : AsyncViewUtils.splitKind(now.pending, now.rows),
  });

  public readonly sections = computed(() => {
    const groups = AlertGroupUtils.split(this.store.alerts());
    return [
      {id: 'needs-you', heading: 'Needs you', items: groups.needsYou},
      {id: 'information', heading: 'For your information', items: groups.information},
    ].filter(section => section.items.length > 0);
  });

  /** The server's count, the same figure as the Alerts badge, so the two never disagree. */
  public readonly alertsSubtitle = computed(() => {
    const count = this.store.unreadCount();
    if (count > 0) {
      return `${count} unread ${count === 1 ? 'alert needs' : 'alerts need'} you`;
    }
    return 'Nothing new needs you';
  });

  /** The search box's text; the store debounces it into the query. */
  public readonly query = linkedSignal(() => this.store.search());

  public readonly emptyTitle = computed(() => {
    if (this.searching()) {
      return 'No matching alerts';
    }
    return this.store.filter() === 'all' ? 'No alerts' : `No ${this.store.filter()} alerts`;
  });

  public readonly emptySubtext = computed(() => {
    if (this.searching()) {
      return 'Try a different search or filter.';
    }
    return this.store.filter() === 'all'
      ? 'All your accounts are healthy.'
      : 'Try a different filter.';
  });

  /** Only a narrowed list has a way out; an empty inbox has nothing to widen. */
  public readonly canShowAll = computed(() => this.searching() || this.store.filter() !== 'all');

  public readonly activeFilterCount = computed(() => (this.store.filter() === 'all' ? 0 : 1));
  public readonly appliedFilters = computed<FilterBarChip[]>(() =>
    this.store.filter() === 'all'
      ? []
      : [{id: ALERT_FILTER_CHIP_ID, label: ALERT_FILTER_LABELS[this.store.filter()]}]
  );

  constructor() {
    inject(CmnPageActionsService)
      .on(ALERTS_MARK_ALL_READ_ACTION)
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.markAllRead());
    this.store.applySearch(this.query);
    // Undo stays open while the page is in view: leaving it, or hiding the app (a phone
    // backgrounds a tab and may drop it without a close event), tells the server of each dismissal.
    inject(DestroyRef).onDestroy(() => this.store.flushDismissals());
    fromEvent(document, 'visibilitychange')
      .pipe(
        filter(() => document.visibilityState === 'hidden'),
        takeUntilDestroyed()
      )
      .subscribe(() => this.store.flushDismissals());
  }

  public clearFilter(): void {
    this.store.setFilter('all');
  }

  /** The empty state's way out: back to the unfiltered, unsearched list. */
  public showAll(): void {
    this.clearFilter();
    this.query.set('');
  }

  public iconFor(type: AlertType): LucideIconName {
    return AlertTypeUtils.meta(type).icon;
  }

  public markAllRead(): void {
    if (this.store.unreadCount() === 0 && !this.store.alerts().some(a => !a.isRead)) {
      return;
    }
    this.store.markAllRead();
    this.toast.show('All alerts marked as read', 'success');
  }

  public dismiss(item: Alert): void {
    const undoable = this.store.dismiss(item);
    if (this.selected()?.id === item.id) {
      this.detailOpen.set(false);
    }
    this.toast.show(
      'Alert dismissed',
      'info',
      undoable ? {action: {label: 'Undo', run: () => this.undoDismiss(item.id)}} : undefined
    );
  }

  /** Opens the alert's detail and reads it. */
  public select(item: Alert): void {
    this.selected.set(item);
    this.detailOpen.set(true);
    if (!item.isRead) {
      this.store.markRead(item.id);
    }
  }

  /** ArrowDown and ArrowUp in the list move the selection one row, through both groups. */
  public step(direction: 1 | -1): void {
    const rows = this.sections().flatMap(section => section.items);
    const current = rows.findIndex(row => row.id === this.selected()?.id);
    const next = rows[Math.min(rows.length - 1, Math.max(0, current + direction))];
    if (next) {
      this.select(next);
    }
  }

  /** The alert's one action: goes where the alert is about and closes the detail. */
  public act(item: Alert): void {
    this.detailOpen.set(false);
    const navigation = AlertDestinationUtils.resolve(item);
    if (navigation?.kind === 'external') {
      window.open(navigation.url, '_blank', 'noopener,noreferrer');
    } else if (navigation?.kind === 'url') {
      void this.router.navigateByUrl(navigation.url);
    } else if (navigation) {
      void this.router.navigate(navigation.commands);
    }
  }

  private undoDismiss(id: string): void {
    if (!this.store.undoDismiss(id)) {
      this.toast.show("Can't undo: that alert was already dismissed", 'warning');
    }
  }
}
