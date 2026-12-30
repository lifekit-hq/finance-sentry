import {type Nullable} from '@lifekit-hq/ui';

import {type BudgetSummaryResponse} from '../../../modules/budgets/models/budget/budget.model';
import {type SubscriptionSummary} from '../../../modules/subscriptions/models/subscription/subscription.model';

/** What the More page reads to say one fact about each page past the phone tabs; null when a read failed or was not made. */
export interface MoreFactsReads {
  estimates: Nullable<BudgetSummaryResponse>;
  subscriptions: Nullable<SubscriptionSummary>;
  watchlistCount: Nullable<number>;
  /** Proposals and thesis changes waiting for a verdict; not read without the AI permission. */
  toReviewCount: Nullable<number>;
}
