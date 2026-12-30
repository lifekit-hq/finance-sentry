import {type Nullable} from '@lifekit-hq/ui';

import {type BudgetSummaryResponse} from '../../../modules/budgets/models/budget/budget.model';
import {type SubscriptionSummary} from '../../../modules/subscriptions/models/subscription/subscription.model';
import {AppRoute} from '../../../shared/enums/app-route/app-route.enum';
import {MoneyUtils} from '../../../shared/utils/money.utils';
import {type MoreFactsReads} from '../models/more-facts.model';

/**
 * The one fact the More page says under each page past the phone tabs, as the agreed concept draws
 * them ("On track", "$142.37 a month", "12 names", "1 to review"). Null draws no line: a fact is
 * left out rather than guessed when its read failed or there is nothing to say.
 */
export class MoreFactUtils {
  /** Each page's fact by its nav route. */
  public static byRoute(reads: MoreFactsReads): Readonly<Record<string, Nullable<string>>> {
    return {
      [AppRoute.Budgets]: MoreFactUtils.estimates(reads.estimates),
      [AppRoute.Subscriptions]: MoreFactUtils.subscriptions(reads.subscriptions),
      [AppRoute.Watchlist]: MoreFactUtils.watchlist(reads.watchlistCount),
      [AppRoute.LedgerDecisions]: MoreFactUtils.toReview(reads.toReviewCount),
    };
  }

  /**
   * This month against its estimates, judged as the Monthly estimates page does: lines past their
   * estimate first, then whether the month is expected to end past the total. Without enough history
   * there are no estimates to judge by, and while a bank link gap hides part of the spend only a line
   * already past its estimate is certain, so neither says On track.
   */
  public static estimates(summary: Nullable<BudgetSummaryResponse>): Nullable<string> {
    if (!summary?.hasEnoughHistory || summary.items.length === 0) {
      return null;
    }
    const over = summary.items.filter(item => item.isOverBudget).length;
    if (over > 0) {
      return `${over} over estimate`;
    }
    if (summary.spendIncomplete) {
      return null;
    }
    return summary.expectedMonthEnd > summary.totalEstimate ? 'Off pace' : 'On track';
  }

  /** The Subscriptions page's monthly total: subscriptions and installments together, in the summary's currency. */
  public static subscriptions(summary: Nullable<SubscriptionSummary>): Nullable<string> {
    if (!summary || summary.combined.activeCount === 0) {
      return null;
    }
    return `${MoneyUtils.format(summary.combined.monthly, summary.currency)} a month`;
  }

  public static watchlist(count: Nullable<number>): Nullable<string> {
    if (!count) {
      return null;
    }
    return `${count} ${count === 1 ? 'name' : 'names'}`;
  }

  public static toReview(count: Nullable<number>): Nullable<string> {
    return count ? `${count} to review` : null;
  }
}
