import {type Nullable} from '@lifekit-hq/ui';

import {type RecommendationDto} from '../../../shared/models/recommendation/recommendation.model';
import {MoneyUtils} from '../../../shared/utils/money.utils';
import {
  RECOMMENDATION_ACTION_LABEL,
  RECOMMENDATION_TRIGGER_LABEL,
} from '../constants/recommendation/recommendation.constants';

const EN_US = 'en-US';
const QUANTITY_FRACTION_DIGITS = 4;
const SHARES = 'shares';
const PCT_FRACTION_DIGITS = 1;
const WHOLE_DOLLARS = 0;
const ORDER_SEPARATOR = ' / ';
const FALLBACK_VENUE = 'your broker';

export type OutcomeTone = 'gain' | 'loss';

export class RecommendationUtils {
  /**
   * The size line under the headline: "Sell 348 shares (about $2,080), taking it from 23.0% to 15.0% of book", and a
   * coin in its own units: "Buy 615.7635 XRP (about $500)". Hold carries no size; it reads as the position kept at its
   * current share.
   */
  public static sizeLine(rec: RecommendationDto): string {
    const share = RecommendationUtils.shareClause(rec);
    if (rec.action === 'Hold') {
      const current = RecommendationUtils.pct(rec.shareOfBookBeforePct);
      return current ? `Keep the position at ${current} of book` : 'Keep the position as it is';
    }

    const verb = rec.action === 'Add' ? 'Buy' : 'Sell';
    const quantity = RecommendationUtils.quantity(rec.sizeShares);
    const unit = rec.isCoin ? rec.ticker : SHARES;
    const usd = rec.sizeUsd === null ? null : RecommendationUtils.aboutUsd(rec.sizeUsd);
    const all = rec.action === 'Exit' ? 'all ' : '';
    let line: string;
    if (quantity && usd) {
      line = `${verb} ${all}${quantity} ${unit} (about ${usd})`;
    } else if (quantity) {
      line = `${verb} ${all}${quantity} ${unit}`;
    } else if (usd) {
      line = `${verb} about ${usd}`;
    } else {
      line = rec.action === 'Exit' ? 'Sell the whole position' : `${verb} - size not set`;
    }
    return share ? `${line}, ${share}` : line;
  }

  /** "taking it from 23.0% to 15.0% of book", or empty when either share is unknown. */
  public static shareClause(rec: RecommendationDto): string {
    const before = RecommendationUtils.pct(rec.shareOfBookBeforePct);
    const after = RecommendationUtils.pct(rec.shareOfBookAfterPct);
    return before && after ? `taking it from ${before} to ${after} of book` : '';
  }

  /**
   * The one figure on a queue row: what the move is worth ("$6,420"), or for a Hold the share of book it keeps
   * ("23.1%"); empty when the proposal carries neither.
   */
  public static rowValue(rec: RecommendationDto): string {
    if (rec.action === 'Hold') {
      return RecommendationUtils.pct(rec.shareOfBookBeforePct);
    }
    return rec.sizeUsd === null ? '' : RecommendationUtils.aboutUsd(rec.sizeUsd);
  }

  /** What became of a decided proposal: placed or not at the broker, or why it closed undecided. */
  public static outcome(rec: RecommendationDto): string {
    switch (rec.status) {
      case 'Expired':
        return 'Expired without a decision';
      case 'Superseded':
        return 'Replaced by a newer proposal';
      case 'Rejected':
        return rec.decisionNote ? `Rejected: ${rec.decisionNote}` : 'Rejected';
      case 'Pending':
        return '';
      case 'Confirmed':
        break;
    }
    switch (rec.execution) {
      case 'Executed':
        return 'Placed at the broker';
      case 'Unexecuted':
        return 'Not placed within a week';
      case 'Pending':
        return 'Waiting for a matching fill';
      case 'NotApplicable':
        return 'No order needed';
    }
  }

  /**
   * The name against the S&P 500 since the decision, signed; empty until scored. Where the owner's decision has a
   * direction it reads as the decision's value ("decision +3.2 pts vs S&P 500"); a rejected Hold has none, so it
   * reads as the plain name figure ("name +3.2 pts vs S&P 500").
   */
  public static excessLine(rec: RecommendationDto): string {
    const figure = RecommendationUtils.excessFigure(rec);
    return figure ? `${RecommendationUtils.excessSubject(rec)} ${figure} vs S&P 500` : '';
  }

  /** The figure of {@link excessLine} on its own, for a row's amount column ("+3.2 pts"); empty until scored. */
  public static excessFigure(rec: RecommendationDto): string {
    const value = RecommendationUtils.excessValue(rec);
    return value === null ? '' : `${RecommendationUtils.signed(value)} pts`;
  }

  /** What that figure measures, the amount's muted second line ("decision vs S&P 500"); empty until scored. */
  public static excessBasis(rec: RecommendationDto): string {
    return RecommendationUtils.excessValue(rec) === null
      ? ''
      : `${RecommendationUtils.excessSubject(rec)} vs S&P 500`;
  }

  /**
   * A queue row's muted fact line. A pending proposal names its move and what raised it; a decided one names the
   * move and what became of it in a word or two. The outcome's full words, a rejection's reason and the day are
   * left to the detail: beside the S&P 500 basis on a 390px row they cut the move to its first letter.
   */
  public static rowFacts(rec: RecommendationDto): string[] {
    const move = RECOMMENDATION_ACTION_LABEL[rec.action];
    if (rec.status === 'Pending') {
      return [move, RECOMMENDATION_TRIGGER_LABEL[rec.triggerKind]];
    }
    return [move, RecommendationUtils.rowOutcome(rec)];
  }

  private static rowOutcome(rec: RecommendationDto): string {
    switch (rec.status) {
      case 'Expired':
        return 'Expired';
      case 'Superseded':
        return 'Replaced';
      case 'Rejected':
        return 'Rejected';
      case 'Pending':
        return '';
      case 'Confirmed':
        break;
    }
    switch (rec.execution) {
      case 'Executed':
        return 'Placed';
      case 'Unexecuted':
        return 'Not placed';
      case 'Pending':
        return 'Awaiting fill';
      case 'NotApplicable':
        return 'No order needed';
    }
  }

  private static excessValue(rec: RecommendationDto): Nullable<number> {
    if (rec.decisionValuePct !== null) {
      return rec.decisionValuePct;
    }
    return rec.excessReturnPct !== null && rec.status === 'Rejected' ? rec.excessReturnPct : null;
  }

  private static excessSubject(rec: RecommendationDto): string {
    return rec.decisionValuePct === null ? 'name' : 'decision';
  }

  /** Gain when the decision added value against the S&P 500 since it was made, loss when it cost value; none at par or without one. */
  public static excessTone(rec: RecommendationDto): Nullable<OutcomeTone> {
    const value = rec.decisionValuePct;
    if (value === null || value === 0) {
      return null;
    }
    return value > 0 ? 'gain' : 'loss';
  }

  private static signed(value: number): string {
    return `${value > 0 ? '+' : ''}${RecommendationUtils.number(value, PCT_FRACTION_DIGITS)}`;
  }

  /** Where the owner places the order: the proposal's venue ("Revolut X"), or "your broker" when it names none. */
  public static venue(rec: RecommendationDto): string {
    return rec.venue ?? FALLBACK_VENUE;
  }

  /** The no-trade wall's line, naming the venue the owner opens to place the order. */
  public static noTradeWall(rec: RecommendationDto): string {
    return `Open ${RecommendationUtils.venue(rec)} and place it yourself. Confirming only records your decision.`;
  }

  /** "SELL 348 GRAB / LIMIT 3.13 USD DAY / IBKR" as its three lines: the order, the price terms, the venue. */
  public static orderLines(orderText: Nullable<string>): string[] {
    return orderText
      ? orderText
          .split(ORDER_SEPARATOR)
          .map(line => line.trim())
          .filter(line => line !== '')
      : [];
  }

  /** Oldest first, the order the queue works through. */
  public static oldestFirst(items: readonly RecommendationDto[]): RecommendationDto[] {
    return [...items].sort(
      (a, b) => new Date(a.createdAt).getTime() - new Date(b.createdAt).getTime()
    );
  }

  private static pct(value: Nullable<number>): string {
    return value === null ? '' : `${RecommendationUtils.number(value, PCT_FRACTION_DIGITS)}%`;
  }

  private static quantity(value: Nullable<number>): string {
    return value === null || value <= 0
      ? ''
      : new Intl.NumberFormat(EN_US, {maximumFractionDigits: QUANTITY_FRACTION_DIGITS}).format(
          value
        );
  }

  private static aboutUsd(value: number): string {
    return MoneyUtils.format(value, 'USD', {maxFractionDigits: WHOLE_DOLLARS});
  }

  private static number(value: number, digits: number): string {
    return new Intl.NumberFormat(EN_US, {
      minimumFractionDigits: digits,
      maximumFractionDigits: digits,
    }).format(value);
  }
}
