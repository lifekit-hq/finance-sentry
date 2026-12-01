import {DatePipe, NgTemplateOutlet} from '@angular/common';
import {ChangeDetectionStrategy, Component, inject, input} from '@angular/core';
import {
  AsyncStateComponent,
  CardComponent,
  IconComponent,
  ListItemRowComponent,
  SkeletonComponent,
} from '@lifekit-hq/ui';

import {HeadlineBadgeComponent} from '../../../../shared/components/headline-badge/headline-badge.component';
import {BOOK_VS_SPY_BASIS_NOTE} from '../../constants/book-performance/book-performance.constants';
import {BookPerformanceStore} from '../../store/book-performance/book-performance.store';

/**
 * The brokerage book against SPY (and QQQ over the same dates, when measured) over the model's two headline
 * windows (finance-framework P2): the rolling 12 months and since inception, each the book's time-weighted return
 * (M3) against the benchmark's (M9) over the same dates, so deposits and withdrawals move neither. A headline
 * window not measured yet says so instead of borrowing a shorter one; the since-inception row shows once the
 * server serves that period (issue 1575). The 3M period follows as a labelled context row, then the sleeve's
 * stored sustained-underperformance flag when set, and one basis line (money-semantics §10) under the figures.
 * Renders nothing while none of those windows was measured for both, and a retryable error when the request fails.
 */
@Component({
  selector: 'fns-book-vs-spy',
  imports: [
    AsyncStateComponent,
    CardComponent,
    IconComponent,
    DatePipe,
    HeadlineBadgeComponent,
    ListItemRowComponent,
    NgTemplateOutlet,
    SkeletonComponent,
  ],
  templateUrl: './book-vs-spy.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [BookPerformanceStore],
})
export class BookVsSpyComponent {
  public readonly store = inject(BookPerformanceStore);
  public readonly basisNote = BOOK_VS_SPY_BASIS_NOTE;
  /** Home draws it as its own titled card; Accounts embeds the rows in the brokerage panel. */
  public readonly card = input(false);
}
