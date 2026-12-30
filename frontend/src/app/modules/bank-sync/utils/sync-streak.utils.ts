import {type Nullable} from '@lifekit-hq/ui';

import {type Institution} from '../../../shared/models/wealth/wealth.model';
import {
  type InstitutionStreak,
  type SyncStreakAccount,
} from '../models/sync-streak/sync-streak.model';

const ONE_DAY = 1;
/** The streak kind of a bank account, which is counted on its own id and never by provider. */
const BANK_ACCOUNT_KIND = 'BankAccount';

/** An institution's unattended days, read from the streaks of the subjects it syncs. */
export class SyncStreakUtils {
  /**
   * A bank is counted through its accounts, so its run is its shortest account's; a broker or exchange
   * reports no accounts to the streak, so its credential (matched by provider) stands for it. A bank
   * account's run never stands for another bank on the same provider. Null when the streak has nothing
   * for the institution.
   */
  public static forInstitution(
    institution: Pick<Institution, 'provider' | 'accounts' | 'cards'>,
    streaks: readonly SyncStreakAccount[]
  ): Nullable<InstitutionStreak> {
    const ids = new Set([
      ...institution.accounts.map(account => account.accountId),
      ...(institution.cards ?? []).flatMap(card => card.accounts.map(account => account.accountId)),
    ]);
    const byAccount = streaks.filter(streak => ids.has(streak.id));
    const matched =
      byAccount.length > 0
        ? byAccount
        : streaks.filter(
            streak => streak.kind !== BANK_ACCOUNT_KIND && streak.provider === institution.provider
          );
    if (matched.length === 0) {
      return null;
    }
    return {
      days: Math.min(...matched.map(streak => streak.currentDays)),
      held: matched.some(streak => streak.awaitingReconsent),
    };
  }

  /** "23 days in a row", or why the count is waiting. */
  public static label(streak: InstitutionStreak): string {
    if (streak.held) {
      return 'Held until you renew consent';
    }
    return `${streak.days} ${streak.days === ONE_DAY ? 'day' : 'days'} in a row`;
  }
}
