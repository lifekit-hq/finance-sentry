import {type Nullable} from '@lifekit-hq/ui';

import {
  LOOK_THROUGH_ONLY_CASH,
  LOOK_THROUGH_SOURCE_LABEL,
  LOOK_THROUGH_TOP_COUNT,
  LOOK_THROUGH_UNAVAILABLE,
  LOOK_THROUGH_UNLISTED,
  READING_BUSINESS_CAP_NOTE,
  READING_BUSINESS_SUFFIX,
  READING_LABEL,
  READING_NOT_READ,
  READING_PRICE_TAG_BASIS,
  READING_PRICE_TAG_MEANING,
  READING_TIMING_DECIDES_NOTHING,
  READING_TIMING_LABEL,
  SCORECARD_MISSING,
  SCORECARD_NOT_APPLICABLE,
  SCORECARD_NOT_SCORED,
  SCORECARD_SCORE_OUT_OF,
  SCORECARD_STALE_NOTE,
  SCORECARD_UNKNOWN,
  VERDICT_AXIS_LABEL,
  VERDICT_CONDITION_SUBJECT,
  VERDICT_CONDITION_UNIT,
  VERDICT_HELD_ROW_PREFIX,
  VERDICT_OPERATOR_LABEL,
  VERDICT_TURNS_BUY_PREFIX,
} from '../constants/scorecard/scorecard.constants';
import {
  type LookThroughHoldingDto,
  type LookThroughHoldingView,
  type LookThroughView,
  type ScorecardAxisView,
  type ScorecardBusinessAxis,
  type ScorecardCrowdingAxis,
  type ScorecardDto,
  type ScorecardFact,
  type ScorecardFundamentalsAxis,
  type ScorecardLookThroughDto,
  type ScorecardPriceTagAxis,
  type ScorecardReadingView,
  type ScorecardStructureAxis,
  type ScorecardTimingAxis,
  type ScorecardValuationAxis,
  type ScorecardVerdictSummary,
  type VerdictConditionDto,
  type VerdictConditionView,
  type VerdictDto,
  type VerdictRuleView,
  type VerdictTrailStep,
} from '../models/scorecard/scorecard.model';
import {MoneyUtils} from './money.utils';

const PERCENT = 100;
const PERCENT_DIGITS = 1;
const RATIO_DIGITS = 2;
const PE_DIGITS = 1;
const UNARY_OPERATORS = new Set(['Is', 'IsNot', 'IsOneOf', 'IsMissing']);

/** The Business score the BUY rules need; a reading below it shows as a point against the word. */
const BUSINESS_BUY_BAR = 50;

type MaybeFact = Nullable<ScorecardFact>;

const capitalise = (text: string): string => text.charAt(0).toUpperCase() + text.slice(1);

/**
 * Turns a scorecard (spec 726 US2) into what its drill-down shows: each axis with the facts behind it,
 * and the rule table with each condition's threshold and the value it read. Display only: the word and
 * every condition's outcome come from the backend's rule table, never recomputed here.
 */
export class ScorecardUtils {
  /**
   * The drill-down parts in their fixed order: the three readings the word comes from (Business, the price tag, the timing
   * note; a fund has only the timing note), then the facts behind the timing note and the price: structure, fundamentals,
   * crowding and valuation.
   */
  public static axes(card: ScorecardDto): ScorecardAxisView[] {
    return [
      ...(card.business ? [ScorecardUtils.businessAxis(card.business)] : []),
      ...(card.priceTag ? [ScorecardUtils.priceTagAxis(card.priceTag)] : []),
      ...(card.timing ? [ScorecardUtils.timingAxis(card.timing)] : []),
      ScorecardUtils.structure(card.structure),
      ScorecardUtils.fundamentals(card.fundamentals),
      ScorecardUtils.crowding(card.crowding),
      ScorecardUtils.valuation(card.valuation),
    ];
  }

  /**
   * The readings the word comes from, side by side: Business, the price tag and the timing note, each as a headline and one
   * line behind it. A fund has no Business or price tag, so only its timing note shows. Empty when the API sent none.
   */
  public static readings(card: ScorecardDto): ScorecardReadingView[] {
    return [
      ...(card.business ? [ScorecardUtils.businessReading(card.business)] : []),
      ...(card.priceTag ? [ScorecardUtils.priceTagReading(card.priceTag)] : []),
      ...(card.timing ? [ScorecardUtils.timingReading(card.timing)] : []),
    ];
  }

  /**
   * An ETF's look-through basis (issue #1324): the share of top-10 weight outside cash reading BUY or better against the
   * bar, where the holdings came from, and each holding with its own word or as cash. Null for every other name.
   * `degraded` marks a basis that is not the full top 10 read (some holding unscored, fewer than ten listed, or none
   * found), with the backend's `note`.
   */
  public static lookThrough(card: ScorecardDto): Nullable<LookThroughView> {
    const basis = card.lookThrough;
    if (!basis) {
      return null;
    }
    return {
      headline: ScorecardUtils.lookThroughHeadline(basis),
      sourceLine: ScorecardUtils.lookThroughSource(basis),
      degraded: basis.status !== 'complete',
      note: basis.note,
      holdings: basis.holdings.map(ScorecardUtils.lookThroughHolding),
    };
  }

  /** The whole ordered rule table, each condition in words with the value it read. */
  public static rules(verdict: VerdictDto): VerdictRuleView[] {
    return verdict.rules.map(rule => ({
      id: rule.id,
      word: rule.word,
      description: rule.description,
      matched: rule.matched,
      fired: rule.fired,
      conditions: rule.conditions.map(c => ScorecardUtils.condition(c)),
    }));
  }

  /**
   * The audit trail behind the word: the rule table in the order the rules are tried, numbered, up to and
   * including the rule that fired (the first match decides, so the rules after it were never consulted). A table
   * that names no fired rule is returned whole.
   */
  public static trail(verdict: VerdictDto): VerdictTrailStep[] {
    const rules = ScorecardUtils.rules(verdict);
    const firedAt = rules.findIndex(r => r.id === verdict.firedRuleId);
    const tried = firedAt === -1 ? rules : rules.slice(0, firedAt + 1);
    return tried.map((rule, index) => ({...rule, number: index + 1}));
  }

  /** The line saying what would turn the verdict into BUY, as one sentence; null where the API names no bar. */
  public static turnsBuyLine(turnsBuyWhen: Nullable<string>): Nullable<string> {
    return turnsBuyWhen ? `${VERDICT_TURNS_BUY_PREFIX} ${turnsBuyWhen}.` : null;
  }

  /** The same bar worded for a held position's list row: what would change the word, not advice to add. */
  public static heldRowLine(turnsBuyWhen: Nullable<string>): Nullable<string> {
    return turnsBuyWhen ? `${VERDICT_HELD_ROW_PREFIX} ${turnsBuyWhen}.` : null;
  }

  /** A symbol whose verdict could not be read (a failed batch): no word, and the reason a chip's dash states. */
  public static unreadable(symbol: string): ScorecardVerdictSummary {
    return {symbol, word: null, firedRuleId: null, turnsBuyWhen: null, gapReason: 'unreadable'};
  }

  /** The description of the rule that fired, or null when the table names none. */
  public static firedRule(verdict: VerdictDto): Nullable<string> {
    return verdict.rules.find(r => r.id === verdict.firedRuleId)?.description ?? null;
  }

  /** A fraction as a signed percent: 0.123 → "+12.3%", -0.05 → "-5.0%". */
  public static signedPercent(fraction: Nullable<number>): Nullable<string> {
    return fraction === null ? null : ScorecardUtils.signed(fraction * PERCENT, '%');
  }

  /** A snake_case reason code as words, and a "Cheap|Fair" list as "Cheap or Fair": "no_regime_data" → "no regime data". */
  public static humanize(code: string): string {
    return code.replaceAll('_', ' ').replaceAll('|', ' or ');
  }

  private static lookThroughHeadline(basis: ScorecardLookThroughDto): string {
    if (basis.buyWeightSharePct === null) {
      return basis.holdings.length > 0 && basis.holdings.every(h => h.cash === true)
        ? LOOK_THROUGH_ONLY_CASH
        : LOOK_THROUGH_UNAVAILABLE;
    }
    return (
      `${ScorecardUtils.percentOfFund(basis.buyWeightSharePct)} of the ${ScorecardUtils.lookThroughBasis(basis)} ` +
      `reads BUY or better · BUY needs more than ${ScorecardUtils.percentOfFund(basis.buyWeightSharePctRequired)}`
    );
  }

  /** What the share is taken over, worded as the backend's verdict reason words it: the listed lines outside cash. */
  private static lookThroughBasis(basis: ScorecardLookThroughDto): string {
    const weight =
      basis.holdings.length < LOOK_THROUGH_TOP_COUNT ? 'listed weight' : 'top 10 weight';
    return (basis.cashWeightPct ?? 0) > 0 ? `${weight} outside cash` : weight;
  }

  private static lookThroughSource(basis: ScorecardLookThroughDto): Nullable<string> {
    if (basis.source === null || basis.holdings.length === 0) {
      return null;
    }
    return (
      `${LOOK_THROUGH_SOURCE_LABEL[basis.source]} · the top ${basis.holdings.length} ` +
      `cover ${ScorecardUtils.percentOfFund(basis.coveredWeightPct)} of the fund`
    );
  }

  private static lookThroughHolding(holding: LookThroughHoldingDto): LookThroughHoldingView {
    const listedAs = holding.listedSymbol ?? null;
    return {
      label: holding.symbol ?? holding.name ?? LOOK_THROUGH_UNLISTED,
      name: holding.symbol === null ? null : holding.name,
      weight: ScorecardUtils.percentOfFund(holding.weightPct),
      word: holding.word ?? 'NotScored',
      scored: holding.word !== null && holding.word !== 'NotScored',
      cash: holding.cash === true,
      listedAs: listedAs !== null && listedAs !== holding.symbol ? listedAs : null,
    };
  }

  private static percentOfFund(percent: number): string {
    return `${Number.isInteger(percent) ? percent : percent.toFixed(PERCENT_DIGITS)}%`;
  }

  private static condition(condition: VerdictConditionDto): VerdictConditionView {
    const unit = VERDICT_CONDITION_UNIT[condition.axis];
    const operator = VERDICT_OPERATOR_LABEL[condition.operator];
    const unary = UNARY_OPERATORS.has(condition.operator);
    const subject =
      condition.subject ??
      (unary ? VERDICT_AXIS_LABEL[condition.axis] : VERDICT_CONDITION_SUBJECT[condition.axis]);
    const threshold =
      condition.threshold === null
        ? ''
        : ` ${unary ? ScorecardUtils.humanize(condition.threshold) : condition.threshold + unit}`;
    let actual = SCORECARD_MISSING;
    if (condition.actual !== null) {
      actual = unary ? ScorecardUtils.humanize(condition.actual) : condition.actual + unit;
    }
    return {text: `${subject} ${operator}${threshold}`, actual, met: condition.met};
  }

  private static businessReading(axis: ScorecardBusinessAxis): ScorecardReadingView {
    if (axis.score === null) {
      return {
        key: 'business',
        label: READING_LABEL.business,
        value: READING_NOT_READ,
        detail: axis.unreadReason ?? '',
        tone: 'unread',
      };
    }
    const scored = axis.checks.filter(c => c.state === 'Scored').length;
    const capNote = axis.capReason ? READING_BUSINESS_CAP_NOTE[axis.capReason] : null;
    return {
      key: 'business',
      label: READING_LABEL.business,
      value: `${axis.score}${READING_BUSINESS_SUFFIX}`,
      detail:
        capNote ?? `${scored} of ${axis.checks.length} checks scored over ${axis.yearsRead} years.`,
      tone: axis.score >= BUSINESS_BUY_BAR ? 'positive' : 'negative',
    };
  }

  private static priceTagReading(axis: ScorecardPriceTagAxis): ScorecardReadingView {
    const tones = {
      Cheap: 'positive',
      Fair: 'positive',
      Rich: 'negative',
      Unread: 'unread',
    } as const;
    return {
      key: 'priceTag',
      label: READING_LABEL.priceTag,
      value: axis.class === 'Unread' ? READING_NOT_READ : axis.class,
      detail: READING_PRICE_TAG_MEANING,
      tone: tones[axis.class],
    };
  }

  private static timingReading(axis: ScorecardTimingAxis): ScorecardReadingView {
    return {
      key: 'timing',
      label: READING_LABEL.timing,
      value: READING_TIMING_LABEL[axis.note],
      detail: READING_TIMING_DECIDES_NOTHING,
      tone: axis.note === 'unread' ? 'unread' : 'neutral',
    };
  }

  private static businessAxis(axis: ScorecardBusinessAxis): ScorecardAxisView {
    const capNote = axis.capReason ? READING_BUSINESS_CAP_NOTE[axis.capReason] : null;
    return {
      axis: 'Business',
      label: VERDICT_AXIS_LABEL.Business,
      summary:
        axis.score === null ? SCORECARD_NOT_SCORED : `${axis.score} / ${SCORECARD_SCORE_OUT_OF}`,
      facts: axis.checks.map(check => ({
        label: capitalise(check.id),
        value: ScorecardUtils.checkValue(check),
      })),
      notes: [
        ...(capNote ? [capNote] : []),
        ...(axis.unreadReason ? [capitalise(axis.unreadReason)] : []),
        ...axis.checks.filter(c => c.state !== 'Unread').map(c => capitalise(c.detail)),
      ],
    };
  }

  private static checkValue(check: ScorecardBusinessAxis['checks'][number]): string {
    if (check.state === 'LeftOut') {
      return 'Left out';
    }
    if (check.state === 'Unread' || check.score === null) {
      return READING_NOT_READ;
    }
    return `${check.score} / ${SCORECARD_SCORE_OUT_OF}`;
  }

  private static priceTagAxis(axis: ScorecardPriceTagAxis): ScorecardAxisView {
    const money = (value: Nullable<number>): Nullable<string> =>
      value === null ? null : MoneyUtils.format(value, axis.currency);
    const range = (low: Nullable<number>, high: Nullable<number>): Nullable<string> =>
      low === null || high === null ? null : `${money(low)} to ${money(high)}`;
    return {
      axis: 'PriceTag',
      label: VERDICT_AXIS_LABEL.PriceTag,
      summary: axis.class === 'Unread' ? READING_NOT_READ : axis.class,
      facts: ScorecardUtils.present([
        ScorecardUtils.fact('Price', money(axis.price)),
        ScorecardUtils.fact('Fair value', range(axis.fairLow, axis.fairHigh)),
        ScorecardUtils.fact('DCF range', range(axis.dcfLow, axis.dcfHigh)),
        ScorecardUtils.fact('Peer value', money(axis.peerValue)),
        ScorecardUtils.fact(
          'P/E vs own average',
          axis.ownHistoryPremiumPct === null
            ? null
            : ScorecardUtils.signed(axis.ownHistoryPremiumPct, '%')
        ),
        ScorecardUtils.fact('Turns BUY below', money(axis.turnsBuyBelow)),
        ScorecardUtils.fact('Rests on', READING_PRICE_TAG_BASIS[axis.basis]),
      ]),
      notes: [capitalise(axis.reason)],
    };
  }

  private static timingAxis(axis: ScorecardTimingAxis): ScorecardAxisView {
    return {
      axis: 'Timing',
      label: VERDICT_AXIS_LABEL.Timing,
      summary: READING_TIMING_LABEL[axis.note],
      facts: ScorecardUtils.present([
        ScorecardUtils.fact('Trend score', axis.score?.toString() ?? null),
        ScorecardUtils.fact('Crowding', axis.crowding),
      ]),
      notes: [axis.reason, READING_TIMING_DECIDES_NOTHING],
    };
  }

  private static structure(axis: ScorecardStructureAxis): ScorecardAxisView {
    let summary = SCORECARD_NOT_SCORED;
    if (axis.adjustedScore !== null) {
      summary = `${axis.adjustedScore} / ${SCORECARD_SCORE_OUT_OF}`;
      if (axis.adjustmentPoints !== 0) {
        summary += ` (raw ${axis.rawScore})`;
      }
    }
    const regime = [
      axis.volatilityRegime && `volatility ${axis.volatilityRegime}`,
      axis.ratesRegime && `rates ${axis.ratesRegime}`,
    ].filter(Boolean);
    const sectorRank =
      axis.sectorRank === null
        ? null
        : `#${axis.sectorRank}${axis.sectorRankDelta ? ` (${ScorecardUtils.signed(axis.sectorRankDelta, '', 0)})` : ''}`;
    return {
      axis: 'Structure',
      label: VERDICT_AXIS_LABEL.Structure,
      summary,
      facts: ScorecardUtils.present([
        ScorecardUtils.fact('Raw score', axis.rawScore?.toString() ?? null),
        ScorecardUtils.fact(
          'Regime adjustment',
          axis.adjustmentPoints === 0
            ? null
            : ScorecardUtils.signed(axis.adjustmentPoints, ' pts', 0)
        ),
        ScorecardUtils.fact('Regime', regime.length > 0 ? regime.join(', ') : null),
        ...ScorecardUtils.windows(axis.returnByWindow, 'Return'),
        ...ScorecardUtils.windows(axis.rsByWindow, 'Relative strength'),
        ScorecardUtils.fact(
          'Extension from 50-day MA',
          ScorecardUtils.signedPercent(axis.extensionFromMa50)
        ),
        ScorecardUtils.fact('Volume vs average', ScorecardUtils.ratio(axis.volumeRatio)),
        ScorecardUtils.fact('Today z-score', ScorecardUtils.fixed(axis.todayZScore, RATIO_DIGITS)),
        ScorecardUtils.fact('Sector rank', sectorRank),
        ScorecardUtils.fact(
          'From 63-day high',
          ScorecardUtils.signedPercent(axis.distanceFrom63dHigh)
        ),
      ]),
      notes: [...axis.regimeRationale, ...axis.notEvaluableReasons].map(ScorecardUtils.humanize),
    };
  }

  private static fundamentals(axis: ScorecardFundamentalsAxis): ScorecardAxisView {
    return {
      axis: 'Fundamentals',
      label: VERDICT_AXIS_LABEL.Fundamentals,
      summary:
        axis.score === null ? SCORECARD_NOT_SCORED : `${axis.score} / ${SCORECARD_SCORE_OUT_OF}`,
      facts: ScorecardUtils.present([
        ScorecardUtils.fact('Revenue YoY', ScorecardUtils.signedPercent(axis.revenueYoy)),
        ScorecardUtils.fact(
          'Gross margin',
          axis.grossMarginLatest === null
            ? null
            : `${(axis.grossMarginLatest * PERCENT).toFixed(PERCENT_DIGITS)}%`
        ),
        ScorecardUtils.fact(
          'Gross margin trend',
          axis.grossMarginTrend === null
            ? null
            : ScorecardUtils.signed(axis.grossMarginTrend * PERCENT, ' pp')
        ),
        ScorecardUtils.fact(
          axis.epsYoyBasis === 'annual_fallback' ? 'EPS YoY (fiscal year)' : 'EPS YoY',
          ScorecardUtils.signedPercent(axis.epsYoy)
        ),
        ScorecardUtils.fact('Basis', axis.basis && ScorecardUtils.humanize(axis.basis)),
      ]),
      notes: axis.notEvaluableReasons.map(ScorecardUtils.humanize),
    };
  }

  private static crowding(axis: ScorecardCrowdingAxis): ScorecardAxisView {
    const early = `${(axis.earlyExtensionThreshold * PERCENT).toFixed(PERCENT_DIGITS)}%`;
    const extended =
      `${(axis.extendedExtensionThreshold * PERCENT).toFixed(PERCENT_DIGITS)}% with volume ` +
      `${axis.extendedVolumeRatioThreshold.toFixed(RATIO_DIGITS)}x`;
    return {
      axis: 'Crowding',
      label: VERDICT_AXIS_LABEL.Crowding,
      summary: axis.class ?? SCORECARD_UNKNOWN,
      facts: ScorecardUtils.present([
        ScorecardUtils.fact(
          'Extension from 50-day MA',
          ScorecardUtils.signedPercent(axis.extensionFromMa50)
        ),
        ScorecardUtils.fact('Volume vs average', ScorecardUtils.ratio(axis.volumeRatio)),
        ScorecardUtils.fact('Early at or below', early),
        ScorecardUtils.fact('Extended at or above', extended),
      ]),
      notes: axis.notEvaluableReason ? [ScorecardUtils.humanize(axis.notEvaluableReason)] : [],
    };
  }

  /** The own-history premium, else the forward P/E against peers (shown as a fact, no rule reads it), else unknown. */
  private static valuationSummary(axis: ScorecardValuationAxis): string {
    if (axis.premiumPct !== null) {
      return `P/E ${ScorecardUtils.signed(axis.premiumPct, '%')} vs its own average`;
    }
    if (axis.peerPremiumPct !== null && axis.peerPremiumPct !== undefined) {
      return `Forward P/E ${ScorecardUtils.signed(axis.peerPremiumPct, '%')} vs peers`;
    }
    return SCORECARD_UNKNOWN;
  }

  private static valuation(axis: ScorecardValuationAxis): ScorecardAxisView {
    if (axis.notApplicable) {
      return {
        axis: 'Valuation',
        label: VERDICT_AXIS_LABEL.Valuation,
        summary: SCORECARD_NOT_APPLICABLE,
        facts: [],
        notes: [],
      };
    }
    const average =
      axis.historyWindowYears === null
        ? 'Own average P/E'
        : `Own ${axis.historyWindowYears}-year average P/E`;
    const notes = axis.notEvaluableReason ? [ScorecardUtils.humanize(axis.notEvaluableReason)] : [];
    return {
      axis: 'Valuation',
      label: VERDICT_AXIS_LABEL.Valuation,
      summary: ScorecardUtils.valuationSummary(axis),
      facts: ScorecardUtils.present([
        ScorecardUtils.fact('Trailing P/E', ScorecardUtils.fixed(axis.trailingPe, PE_DIGITS)),
        ScorecardUtils.fact(average, ScorecardUtils.fixed(axis.trailingPeFiveYearAvg, PE_DIGITS)),
        ScorecardUtils.fact('Forward P/E', ScorecardUtils.fixed(axis.forwardPe, PE_DIGITS)),
        ScorecardUtils.fact(
          axis.peerCount
            ? `Peer median forward P/E (${axis.peerCount} peers)`
            : 'Peer median forward P/E',
          ScorecardUtils.fixed(axis.peerForwardPeMedian ?? null, PE_DIGITS)
        ),
        ScorecardUtils.fact(
          'Price',
          axis.price === null ? null : MoneyUtils.format(axis.price, axis.currency)
        ),
        ScorecardUtils.fact(
          'Consensus target',
          axis.consensusTarget === null
            ? null
            : MoneyUtils.format(axis.consensusTarget, axis.currency)
        ),
        ScorecardUtils.fact(
          'Implied upside',
          axis.impliedUpsidePct === null ? null : ScorecardUtils.signed(axis.impliedUpsidePct, '%')
        ),
      ]),
      notes: axis.isStale ? [SCORECARD_STALE_NOTE, ...notes] : notes,
    };
  }

  private static windows(byWindow: Record<string, Nullable<number>>, label: string): MaybeFact[] {
    return Object.keys(byWindow)
      .sort((a, b) => Number(a) - Number(b))
      .map(days =>
        ScorecardUtils.fact(`${label} ${days}d`, ScorecardUtils.signedPercent(byWindow[days]))
      );
  }

  private static fact(label: string, value: Nullable<string>): MaybeFact {
    return value === null || value === '' ? null : {label, value};
  }

  private static present(facts: MaybeFact[]): ScorecardFact[] {
    return facts.filter((f): f is ScorecardFact => f !== null);
  }

  private static signed(value: number, unit: string, digits = PERCENT_DIGITS): string {
    const text = Math.abs(value).toFixed(digits);
    if (Number(text) === 0) {
      return `${text}${unit}`;
    }
    return `${value > 0 ? '+' : '-'}${text}${unit}`;
  }

  private static ratio(value: Nullable<number>): Nullable<string> {
    return value === null ? null : `${value.toFixed(RATIO_DIGITS)}x`;
  }

  private static fixed(value: Nullable<number>, digits: number): Nullable<string> {
    return value === null ? null : value.toFixed(digits);
  }
}
