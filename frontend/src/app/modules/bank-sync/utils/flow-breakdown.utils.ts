import {type Nullable} from '@lifekit-hq/ui';

import {DateUtils} from '../../../shared/utils/date.utils';
import {type FlowBreakdownItem} from '../models/flow-breakdown/flow-breakdown.model';
import {type GlobalTransactionDto} from '../models/transaction/transaction.model';

const MONTH_KEY_LENGTH = 7;
const PCT_MAX = 100;

/** One category's share of the spending the Breakdown counts, in USD like the Breakdown's own figures. */
export interface CategorySpend {
  /** The merchant category key; `UNCATEGORIZED` for a row with none. */
  category: string;
  totalUsd: number;
  /** Share of the counted spending, 0 to 100. */
  sharePct: number;
}

/** Helpers for turning the flow breakdown's rows and window into ledger drill-down inputs. */
export class FlowBreakdownUtils {
  /**
   * The ledger-shaped transaction behind a breakdown row, so the existing transaction drawer
   * can open it. The breakdown carries no pending flag or posting date, so the row is shown
   * as posted on its date.
   */
  public static toTransaction(item: FlowBreakdownItem): GlobalTransactionDto {
    return {
      transactionId: item.transactionId,
      accountId: item.accountId,
      bankName: item.bankName,
      currency: item.currency,
      amount: item.amount,
      amountUsd: item.amountUsd,
      date: item.date,
      postedDate: item.date,
      description: item.description,
      transactionType: item.direction === 'in' ? 'credit' : 'debit',
      merchantCategory: item.category,
      isPending: false,
      createdAt: item.date,
    };
  }

  /**
   * The counted spending of a breakdown grouped by category, largest first. It sums the same
   * `spending` rows the Breakdown page's Spending figure sums, so the categories add up to it.
   * With an account, only that account's rows (the ledger's scope).
   */
  public static spendingByCategory(
    items: readonly FlowBreakdownItem[],
    accountId: Nullable<string> = null
  ): CategorySpend[] {
    const totals = new Map<string, number>();
    for (const item of items) {
      if (item.bucket !== 'spending' || (accountId && item.accountId !== accountId)) {
        continue;
      }
      const key = item.category ?? 'UNCATEGORIZED';
      totals.set(key, (totals.get(key) ?? 0) + item.amountUsd);
    }
    const all = [...totals.values()].reduce((sum, value) => sum + value, 0);
    return [...totals.entries()]
      .map(([category, totalUsd]) => ({
        category,
        totalUsd,
        sharePct: all === 0 ? 0 : (totalUsd / all) * PCT_MAX,
      }))
      .sort((a, b) => b.totalUsd - a.totalUsd);
  }

  /** The `from`/`to` ledger bounds of a `yyyy-MM` month key; empty for a malformed key. */
  public static monthDates(month: string): {from?: string; to?: string} {
    if (month.length !== MONTH_KEY_LENGTH) {
      return {};
    }
    const [year, monthNumber] = month.split('-').map(Number);
    const lastDay = new Date(Date.UTC(year ?? 0, monthNumber ?? 1, 0));
    return {from: `${month}-01`, to: DateUtils.isoDateUtc(lastDay)};
  }

  /**
   * The ledger search that lands on a row's counterparty, or null when its name appears in none of
   * the text the ledger searches: counterparties match by their own rules, so the name is a search
   * term only when this row's merchant or description spells it.
   */
  public static counterpartyQuery(
    item: Pick<FlowBreakdownItem, 'counterpartyName' | 'merchantName' | 'description'>
  ): Nullable<string> {
    const name = item.counterpartyName?.trim();
    if (!name) {
      return null;
    }
    const needle = name.toLowerCase();
    const spelled = [item.merchantName, item.description].some(text =>
      text?.toLowerCase().includes(needle)
    );
    return spelled ? name : null;
  }
}
