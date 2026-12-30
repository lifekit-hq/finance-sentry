import {inject, Injectable} from '@angular/core';
import {catchError, forkJoin, map, type Observable, of} from 'rxjs';

import {BudgetsService} from '../../../modules/budgets/services/budgets.service';
import {RecommendationService} from '../../../modules/decisions/services/recommendation.service';
import {ThesisRevisionService} from '../../../modules/decisions/services/thesis-revision.service';
import {WatchlistService} from '../../../modules/research/services/watchlist.service';
import {SubscriptionsService} from '../../../modules/subscriptions/services/subscriptions.service';
import {type MoreFactsReads} from '../models/more-facts.model';

/**
 * Reads the existing endpoints behind the More page's facts, all together, so the rows gain their
 * second lines at once rather than one by one. A failed read yields null and leaves its page's line out.
 */
@Injectable({providedIn: 'root'})
export class MoreFactsService {
  private readonly budgets = inject(BudgetsService);
  private readonly subscriptions = inject(SubscriptionsService);
  private readonly watchlist = inject(WatchlistService);
  private readonly recommendations = inject(RecommendationService);
  private readonly thesisRevisions = inject(ThesisRevisionService);

  private static orNull<T>(read$: Observable<T>): Observable<T | null> {
    return read$.pipe(catchError(() => of(null)));
  }

  /** `canReview`: the person holds the AI permission the Decisions reads need. */
  public load(canReview: boolean): Observable<MoreFactsReads> {
    // The month the Monthly estimates page opens on: the viewer's own, not the server's.
    const now = new Date();
    const estimates$ = MoreFactsService.orNull(
      this.budgets.getBudgetSummary(now.getFullYear(), now.getMonth() + 1)
    );
    const subscriptions$ = MoreFactsService.orNull(this.subscriptions.getSummary());
    const watchlistCount$ = MoreFactsService.orNull(
      this.watchlist.getItems().pipe(map(items => items.length))
    );
    const toReviewCount$ = canReview
      ? MoreFactsService.orNull(
          forkJoin([this.recommendations.list(), this.thesisRevisions.list()]).pipe(
            map(([proposals, revisions]) => proposals.pending.length + revisions.pending.length)
          )
        )
      : of(null);
    return forkJoin([estimates$, subscriptions$, watchlistCount$, toReviewCount$]).pipe(
      map(([estimates, subscriptions, watchlistCount, toReviewCount]) => ({
        estimates,
        subscriptions,
        watchlistCount,
        toReviewCount,
      }))
    );
  }
}
