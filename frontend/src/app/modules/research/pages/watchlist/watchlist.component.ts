import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
  ViewContainerRef,
} from '@angular/core';
import {FormControl, FormGroup, ReactiveFormsModule, Validators} from '@angular/forms';
import {
  AlertComponent,
  AsyncStateComponent,
  ButtonComponent,
  CardComponent,
  CmnDialogService,
  ConfirmDialogComponent,
  EmptyStateComponent,
  FormFieldComponent,
  InputComponent,
  InstitutionAvatarComponent,
  ListItemRowComponent,
  ListSectionComponent,
  type Nullable,
  PageComponent,
  PageScrollComponent,
  SkeletonComponent,
  TextareaComponent,
} from '@lifekit-hq/ui';
import {take} from 'rxjs';

import {RowTextComponent} from '../../../../shared/components/row-text/row-text.component';
import {InputHintsDirective} from '../../../../shared/directives/input-hints.directive';
import {ConnectivityService} from '../../../../shared/services/connectivity.service';
import {ViewportService} from '../../../../shared/services/viewport.service';
import {AsyncViewUtils} from '../../../../shared/utils/async-view.utils';
import {DateUtils} from '../../../../shared/utils/date.utils';
import {DialogUtils} from '../../../../shared/utils/dialog.utils';
import {WatchlistDetailComponent} from '../../components/watchlist-detail/watchlist-detail.component';
import {
  PENDING_ID_PREFIX,
  REMOVE_SWIPE_ACTION,
  WATCHLIST_EMPTY_COPY,
} from '../../constants/watchlist/watchlist.constants';
import {type WatchlistRow} from '../../models/watchlist/watchlist.model';
import {WatchlistStore} from '../../store/watchlist/watchlist.store';

const SKELETON_ROWS = 3;
const NOTE_ROWS = 3;
const MAX_TICKER_LENGTH = 20;
const MAX_EXCHANGE_LENGTH = 20;
const MAX_NOTE_LENGTH = 500;

@Component({
  selector: 'fns-watchlist',
  imports: [
    AlertComponent,
    AsyncStateComponent,
    ButtonComponent,
    CardComponent,
    EmptyStateComponent,
    FormFieldComponent,
    InputComponent,
    InputHintsDirective,
    InstitutionAvatarComponent,
    ListItemRowComponent,
    ListSectionComponent,
    PageComponent,
    PageScrollComponent,
    ReactiveFormsModule,
    RowTextComponent,
    SkeletonComponent,
    TextareaComponent,
    WatchlistDetailComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [WatchlistStore],
  templateUrl: './watchlist.component.html',
})
export class WatchlistComponent {
  private readonly dialog = inject(CmnDialogService);
  private readonly viewContainerRef = inject(ViewContainerRef);
  private readonly connectivity = inject(ConnectivityService);

  public readonly store = inject(WatchlistStore);
  public readonly viewport = inject(ViewportService);
  public readonly emptyCopy = WATCHLIST_EMPTY_COPY;
  public readonly removeSwipe = REMOVE_SWIPE_ACTION;
  public readonly skeletonRowCount = SKELETON_ROWS;
  public readonly noteRows = NOTE_ROWS;
  public readonly maxTickerLength = MAX_TICKER_LENGTH;
  public readonly maxExchangeLength = MAX_EXCHANGE_LENGTH;
  public readonly maxNoteLength = MAX_NOTE_LENGTH;

  public readonly view = computed(() => {
    const hasData = this.store.items().length > 0;
    return AsyncViewUtils.resolve({
      isLoading: this.store.isLoadLoading(),
      hasData,
      errorMessage: this.store.loadErrorMessage(),
      offline: this.connectivity.offline() && !hasData,
      lastSyncedAt: null,
    });
  });
  public readonly isEmpty = computed(
    () => this.store.items().length === 0 && !this.store.isFormOpen()
  );

  public readonly form = new FormGroup({
    ticker: new FormControl('', {nonNullable: true, validators: [Validators.required]}),
    exchange: new FormControl('', {nonNullable: true}),
    note: new FormControl('', {nonNullable: true}),
  });

  public readonly detailOpen = signal(false);
  public readonly selectedId = signal<Nullable<string>>(null);
  /** The open row, by id: a removed name leaves nothing to show. */
  public readonly selected = computed(
    () => this.store.rows().find(row => row.id === this.selectedId()) ?? null
  );
  public readonly kind = computed(() =>
    AsyncViewUtils.splitKind(this.view().status === 'loading', this.store.rows().length)
  );

  constructor() {
    // A removed name's sheet or pane closes rather than stay open empty.
    effect(() => {
      if (this.detailOpen() && !this.selected()) {
        untracked(() => this.detailOpen.set(false));
      }
    });
  }

  public select(row: WatchlistRow): void {
    this.selectedId.set(row.id);
    this.detailOpen.set(true);
  }

  /** ArrowDown and ArrowUp in the list move the selection one row. */
  public step(direction: 1 | -1): void {
    const rows = this.store.rows();
    const current = rows.findIndex(row => row.id === this.selectedId());
    const next = rows[Math.min(rows.length - 1, Math.max(0, current + direction))];
    if (next) {
      this.select(next);
    }
  }

  /** The row's one fact line: the exchange when given, and when the name was added. */
  public facts(row: WatchlistRow): string[] {
    const added = `Added ${DateUtils.dayMonth(row.addedAt, true)}`;
    return row.exchange ? [row.exchange, added] : [added];
  }

  public isPending(row: WatchlistRow): boolean {
    return row.id.startsWith(PENDING_ID_PREFIX);
  }

  public canRemove(row: WatchlistRow): boolean {
    return !this.isPending(row) && !this.store.isLoadLoading();
  }

  public submit(): void {
    const {ticker, exchange, note} = this.form.getRawValue();
    if (ticker.trim() === '' || this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    if (this.store.isAddLoading() || this.store.isLoadLoading()) {
      return;
    }
    this.store.add({
      payload: {
        ticker: ticker.trim().toUpperCase(),
        exchange: exchange.trim() || null,
        note: note.trim() || null,
      },
      onAdded: () => this.form.reset(),
    });
  }

  public confirmRemove(row: Pick<WatchlistRow, 'id' | 'ticker'>): void {
    this.dialog
      .open<boolean>(ConfirmDialogComponent, {
        data: {
          title: `Remove ${row.ticker}?`,
          message: `${row.ticker} and its note leave your watchlist.`,
          confirmLabel: 'Remove',
          cancelLabel: 'Keep',
          confirmVariant: 'destructive',
        },
        title: DialogUtils.phoneTitle(`Remove ${row.ticker}?`),
        size: 'sm',
        phone: 'action-sheet',
        cancelLabel: 'Keep',
        viewContainerRef: this.viewContainerRef,
      })
      .afterClosed()
      .pipe(take(1))
      .subscribe(confirmed => {
        if (confirmed === true) {
          this.store.remove(row.id);
        }
      });
  }
}
