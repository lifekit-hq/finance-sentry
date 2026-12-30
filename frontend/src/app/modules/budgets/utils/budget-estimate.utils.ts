import {type Nullable} from '@lifekit-hq/ui';

import {APP_LOCALE} from '../../../shared/constants/date/date.constants';
import {CategoryColourUtils} from '../../../shared/utils/category-colour.utils';
import {ChartColorUtils} from '../../../shared/utils/chart-color.utils';
import {MoneyUtils} from '../../../shared/utils/money.utils';
import {
  BUDGET_NEAR_LIMIT_PCT,
  BUDGET_SOURCE_LINE,
  COUNTERPARTY_ROLE_LINES,
} from '../constants/budget/budget.constants';
import {type BudgetSummaryItem, type SkippedEstimateMonth} from '../models/budget/budget.model';

const MONTH_KEY_PARTS = 2;

export class BudgetEstimateUtils {
  /** "2026-09" -> "September 2026". */
  public static monthLabel(month: string): string {
    const [year, mon] = month.split('-').map(Number);
    return new Date(year, mon - 1, 1).toLocaleDateString(APP_LOCALE, {
      month: 'long',
      year: 'numeric',
    });
  }

  /** ["a"] -> "a", ["a","b"] -> "a and b", ["a","b","c"] -> "a, b and c". */
  public static joinList(items: string[]): string {
    if (items.length <= 1) {
      return items.join('');
    }
    return `${items.slice(0, -1).join(', ')} and ${items[items.length - 1]}`;
  }

  /** Whether a ledger category filter can find the line's spend (false for the counterparty-role lines). */
  public static hasTransactionCategory(line: string): boolean {
    return !COUNTERPARTY_ROLE_LINES.includes(line);
  }

  /** One plain-words sentence per reason for the months the estimates leave out, or null when none are. */
  public static skippedNote(skipped: SkippedEstimateMonth[]): Nullable<string> {
    const named = (reason: SkippedEstimateMonth['reason']) =>
      skipped
        .filter(s => s.reason === reason && s.month.split('-').length === MONTH_KEY_PARTS)
        .map(s => BudgetEstimateUtils.monthLabel(s.month));
    const sentences: string[] = [];

    const excluded = named('excluded');
    if (excluded.length > 0) {
      sentences.push(
        `${BudgetEstimateUtils.joinList(excluded)} ${excluded.length === 1 ? 'is' : 'are'} left out of these estimates.`
      );
    }
    const gaps = named('coverage-gap');
    if (gaps.length > 0) {
      sentences.push(
        `${BudgetEstimateUtils.joinList(gaps)} ${gaps.length === 1 ? 'is' : 'are'} left out because the bank link has a gap there, so a missing month is not read as a cheap one.`
      );
    }
    return sentences.length > 0 ? sentences.join(' ') : null;
  }

  /** Share of the estimate used, 0-100 (clamped); a zero estimate reads as full once anything is spent. */
  public static usedPct(spent: number, estimate: number): number {
    const max = 100;
    if (estimate <= 0) {
      return spent > 0 ? max : 0;
    }
    return Math.min((spent / estimate) * max, max);
  }

  /** The line's fixed category colour, for its mark and its bar. */
  public static categoryColour(category: string): string {
    return ChartColorUtils.css(CategoryColourUtils.of(category));
  }

  /** The bar's colour: red over the estimate, amber near it, the category's own colour otherwise. */
  public static barColour(spent: number, estimate: number, category: string): string {
    if (spent > estimate) {
      return 'var(--color-status-error)';
    }
    if (BudgetEstimateUtils.usedPct(spent, estimate) >= BUDGET_NEAR_LIMIT_PCT) {
      return 'var(--color-status-warning)';
    }
    return BudgetEstimateUtils.categoryColour(category);
  }

  /** The line's warning, worst first: past its estimate, heading past it, or within 10% of it; null when none holds. */
  public static warning(item: BudgetSummaryItem): Nullable<string> {
    if (item.isOverBudget) {
      return 'Over';
    }
    if (item.isOffPace) {
      return 'Off pace';
    }
    const near =
      item.estimate !== null &&
      BudgetEstimateUtils.usedPct(item.spent, item.estimate) >= BUDGET_NEAR_LIMIT_PCT;
    return near ? 'Near limit' : null;
  }

  /** The figure a line leads with: what is left of its estimate, how far past it, or the spend when it has none. */
  public static leadAmount(item: BudgetSummaryItem): number {
    if (item.estimate === null) {
      return item.spent;
    }
    return item.isOverBudget ? item.spent - item.estimate : item.remaining;
  }

  /** What that figure is, the amount's muted second line: "left of $150.00", "over $150.00 estimate" or "spent". */
  public static leadBasis(item: BudgetSummaryItem): string {
    if (item.estimate === null) {
      return 'spent';
    }
    const estimate = MoneyUtils.format(item.estimate);
    return item.isOverBudget ? `over ${estimate} estimate` : `left of ${estimate}`;
  }

  /**
   * A row's muted fact line: what was spent against the estimate, then where the estimate comes from. The spend
   * leads so a narrow row cuts the words, never the figure.
   */
  public static rowFacts(item: BudgetSummaryItem): string[] {
    const source = BUDGET_SOURCE_LINE[item.source];
    return item.estimate === null ? [source] : [`${MoneyUtils.format(item.spent)} spent`, source];
  }
}
