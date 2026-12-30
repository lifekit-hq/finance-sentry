import {NEUTRAL_STEP} from '@lifekit-hq/charts-core';
import {type Nullable} from '@lifekit-hq/ui';

import {MS_PER_DAY} from '../../../shared/constants/date/date.constants';
import {ChartColorUtils} from '../../../shared/utils/chart-color.utils';
import {DateUtils} from '../../../shared/utils/date.utils';
import {MERCHANT_SERIES_STEPS} from '../constants/subscription/subscription.constants';
import {CADENCE_LABELS} from '../constants/subscription/subscription-form.constants';
import {type Subscription, type SubscriptionPlace} from '../models/subscription/subscription.model';

const HASH_SHIFT = 5;
// Detection builds this label itself (`Mobile top-up 0057`); the statement line reads `*MOBI TOP-UP 0857860057`.
const SYNTHESIZED_NAME = /^mobile top-up \d{4}$/i;

export class SubscriptionUtils {
  public static daysUntil(dateStr: string, now: number = Date.now()): number {
    return Math.ceil((new Date(dateStr).getTime() - now) / MS_PER_DAY);
  }

  public static getMerchantColor(name: string): string {
    if (!name) {
      return ChartColorUtils.series(NEUTRAL_STEP);
    }
    let hash = 0;
    for (let i = 0; i < name.length; i++) {
      hash = name.charCodeAt(i) + ((hash << HASH_SHIFT) - hash);
    }
    const steps = MERCHANT_SERIES_STEPS.length;
    return ChartColorUtils.series(MERCHANT_SERIES_STEPS[((hash % steps) + steps) % steps]);
  }

  /** An installment's progress as separate facts: what is paid of the term, then what is left. */
  public static installmentProgress(
    item: Pick<Subscription, 'occurrenceCount' | 'termCount' | 'remainingPayments'>
  ): string[] {
    if (item.termCount) {
      const paid = `${item.occurrenceCount} / ${item.termCount} paid`;
      return item.remainingPayments === null ? [paid] : [paid, `${item.remainingPayments} left`];
    }
    return [`${item.occurrenceCount} payment${item.occurrenceCount === 1 ? '' : 's'}`];
  }

  /**
   * A row's one fact line, by where it is listed: the cadence and the next charge (or the one that
   * was expected and missed); an installment's progress; a row that follows no charges says so.
   */
  public static facts(row: Subscription, place: SubscriptionPlace): string[] {
    const cadence = CADENCE_LABELS[row.cadence];
    const date = DateUtils.dayMonth(row.nextExpectedDate);
    switch (place) {
      case 'unlinked':
      case 'dismissed':
        return [cadence];
      case 'missed':
        return [cadence, `expected ${date}`];
      case 'installment':
        return [
          ...SubscriptionUtils.installmentProgress(row),
          row.isTracked ? `next ${date}` : 'not linked to transactions',
        ];
      case 'completed':
        return [`${row.occurrenceCount} payments`, 'done'];
      default:
        return [cadence, `next ${date}`];
    }
  }

  /**
   * The ledger search that lands on a row's charges, or null when the row has no such text. A
   * detected row is named after a raw statement merchant or description, which the ledger search
   * matches; a hand-typed label or a name detection composes appears on no statement.
   */
  public static chargesQuery(
    item: Pick<Subscription, 'isManual' | 'merchantName'>
  ): Nullable<string> {
    const name = item.merchantName.trim();
    return item.isManual || !name || SYNTHESIZED_NAME.test(name) ? null : name;
  }
}
