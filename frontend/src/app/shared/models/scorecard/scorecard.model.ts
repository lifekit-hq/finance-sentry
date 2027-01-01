import {type Nullable} from '@lifekit-hq/ui';
/** The verdict vocabulary (spec 726 OQ-3); `NotScored` is the non-verdict. */
export type VerdictWord = 'StrongBuy' | 'Buy' | 'Wait' | 'Avoid' | 'NotScored';

/**
 * The reading a verdict condition or reason is about (rules v3): `Business`, the `PriceTag`, or the `Timing` note (a note,
 * never a condition); `Universe` is the outside-universe test and `LookThrough` the ETF table's share of top-10 weight
 * reading BUY or better.
 */
export type VerdictAxis = 'Business' | 'PriceTag' | 'Timing' | 'Universe' | 'LookThrough';

/** A part of the drill-down: the three readings, then the facts behind the timing note and the price. */
export type ScorecardAxisName =
  VerdictAxis | 'Structure' | 'Fundamentals' | 'Crowding' | 'Valuation';

/** What the price tag rests on: both fair-value models, one of them, or the own-history P/E premium as the fallback. */
export type VerdictPriceLens = 'dcf_and_peers' | 'dcf_only' | 'peers_only' | 'own_history';

export type VerdictOperator =
  'LessThan' | 'GreaterThan' | 'AtLeast' | 'AtMost' | 'Is' | 'IsNot' | 'IsOneOf' | 'IsMissing';

/** Which structure value the verdict read: the regime-adjusted one, or raw when there was no regime reading. */
export type VerdictStructureBasis = 'adjusted' | 'raw';

/**
 * One threshold test with the value it read; `actual` null means the axis is missing. `subject` names what it measures
 * where the axis reads more than one value (a fund's BUY and AVOID shares are both `LookThrough`); absent otherwise.
 */
export interface VerdictConditionDto {
  axis: VerdictAxis;
  operator: VerdictOperator;
  threshold: Nullable<string>;
  actual: Nullable<string>;
  met: boolean;
  subject?: Nullable<string>;
}

/** One rule of the ordered table: matched when every condition is met, fired when it is the first match. */
export interface VerdictRuleDto {
  id: string;
  word: VerdictWord;
  description: string;
  matched: boolean;
  fired: boolean;
  conditions: VerdictConditionDto[];
}

/** How an axis stands against the bars: clears them, falls short, has nothing to read, or the rules do not apply. */
export type VerdictReasonStatus = 'Pass' | 'Fail' | 'Missing' | 'NotApplicable';

/** One fact behind the word as a sentence, the value against the rule's bar; `decisive` when the fired rule tested the axis. */
export interface VerdictReasonDto {
  axis: VerdictAxis;
  status: VerdictReasonStatus;
  text: string;
  decisive: boolean;
}

export interface VerdictDto {
  word: VerdictWord;
  rulesVersion: number;
  firedRuleId: string;
  structureBasis: VerdictStructureBasis;
  rules: VerdictRuleDto[];
  /** Derived from the rule table by the backend, never written by a model. One per axis for a scored name. */
  reasons: VerdictReasonDto[];
  /** What has to change for the BUY rules to fire; null when already BUY or better, or not scored. */
  turnsBuyWhen: Nullable<string>;
  /** Why a WAIT waits (a code); absent for every other word and on payloads from before rules v2. */
  waitReason?: Nullable<string>;
  /** The short label of `waitReason`, ready to show beside the word. */
  waitReasonLabel?: Nullable<string>;
  /** What the price tag rests on; null when it read nothing. */
  priceLens?: Nullable<VerdictPriceLens>;
  /** Always null from rules v3: no word rests on the trend alone any more. Kept for payloads from before. */
  note?: Nullable<string>;
}

/**
 * Why a symbol has no verdict to show (issue #1414): the caller is not the owner (`no_role`), the name is
 * outside what the verdict scores (`outside_universe`), or the read failed and may work again (`unreadable`).
 */
export type ScorecardGapReason = 'no_role' | 'outside_universe' | 'unreadable';

/**
 * One symbol's verdict word from the batch read behind the Accounts rows, with what would turn it into BUY.
 * A symbol whose verdict could not be read keeps its row with no word and a `gapReason`, so its chip says why.
 */
export interface ScorecardVerdictSummary {
  symbol: string;
  word: Nullable<VerdictWord>;
  firedRuleId: Nullable<string>;
  /** Set only when there is no word; absent on payloads from before #1414. */
  gapReason?: Nullable<ScorecardGapReason>;
  /** The same line the full scorecard carries; null when there is no bar to name (BUY or better, or not scored). */
  turnsBuyWhen: Nullable<string>;
  /** The named reason of a WAIT, as a short label. */
  waitReasonLabel?: Nullable<string>;
}

/** Fractions stay fractions (0.12 = 12%); window keys are trading days. */
export interface ScorecardStructureAxis {
  rawScore: Nullable<number>;
  adjustedScore: Nullable<number>;
  adjustmentPoints: number;
  regimeRationale: string[];
  volatilityRegime: Nullable<string>;
  ratesRegime: Nullable<string>;
  regimeAsOf: Nullable<string>;
  rsByWindow: Record<string, Nullable<number>>;
  returnByWindow: Record<string, Nullable<number>>;
  extensionFromMa50: Nullable<number>;
  todayZScore: Nullable<number>;
  volumeRatio: Nullable<number>;
  sectorRank: Nullable<number>;
  sectorRankDelta: Nullable<number>;
  distanceFrom63dHigh: Nullable<number>;
  notEvaluableReasons: string[];
}

export interface ScorecardFundamentalsAxis {
  score: Nullable<number>;
  revenueYoy: Nullable<number>;
  grossMarginLatest: Nullable<number>;
  grossMarginTrend: Nullable<number>;
  epsYoy: Nullable<number>;
  basis: Nullable<string>;
  /** `annual_fallback` when EPS growth was read from fiscal years because the quarters could not resolve it. */
  epsYoyBasis?: Nullable<string>;
  notEvaluableReasons: string[];
}

/** `class` is null when there is no extension to classify: an unknown axis, not Normal. */
export interface ScorecardCrowdingAxis {
  class: Nullable<'Early' | 'Normal' | 'Extended'>;
  extensionFromMa50: Nullable<number>;
  volumeRatio: Nullable<number>;
  earlyExtensionThreshold: number;
  extendedExtensionThreshold: number;
  extendedVolumeRatioThreshold: number;
  notEvaluableReason: Nullable<string>;
}

/** One Business check: `score` is null unless `state` is `Scored`; a check that is left out or unread is never a zero. */
export interface ScorecardBusinessCheck {
  id: 'profit' | 'return' | 'growth' | 'strength' | 'dilution';
  state: 'Scored' | 'LeftOut' | 'Unread';
  score: Nullable<number>;
  failed: boolean;
  detail: string;
  inputs: Record<string, Nullable<string>>;
}

/** Business: the 0 to 100 average of the scored checks, or null with `unreadReason`; `capReason` says it was held below 50. */
export interface ScorecardBusinessAxis {
  score: Nullable<number>;
  yearsRead: number;
  capReason: Nullable<'strength_failed' | 'cash_burn_no_profit'>;
  unreadReason: Nullable<string>;
  checks: ScorecardBusinessCheck[];
}

/** The price tag: where the price sits against the fair-value range, in the quote currency's major unit. */
export interface ScorecardPriceTagAxis {
  class: 'Cheap' | 'Fair' | 'Rich' | 'Unread';
  basis: 'dcf_and_peers' | 'dcf_only' | 'peers_only' | 'own_history' | 'none';
  price: Nullable<number>;
  fairLow: Nullable<number>;
  fairHigh: Nullable<number>;
  dcfLow: Nullable<number>;
  dcfHigh: Nullable<number>;
  peerValue: Nullable<number>;
  ownHistoryPremiumPct: Nullable<number>;
  /** For a Rich share: the price below which it reads Fair, so the word can turn BUY. */
  turnsBuyBelow: Nullable<number>;
  currency: Nullable<string>;
  reason: string;
}

/** The timing note: the trend as a note that decides no word. */
export interface ScorecardTimingAxis {
  score: Nullable<number>;
  crowding: Nullable<string>;
  note: 'falling' | 'stretched' | 'steady' | 'unread';
  reason: string;
}

/** Raw facts, never a 0-100 score. `premiumPct` and `impliedUpsidePct` are percents (29.2 = 29.2%). */
export interface ScorecardValuationAxis {
  notApplicable: boolean;
  trailingPe: Nullable<number>;
  trailingPeFiveYearAvg: Nullable<number>;
  historyWindowYears: Nullable<number>;
  premiumPct: Nullable<number>;
  forwardPe: Nullable<number>;
  price: Nullable<number>;
  consensusTarget: Nullable<number>;
  impliedUpsidePct: Nullable<number>;
  currency: Nullable<string>;
  isStale: boolean;
  notEvaluableReason: Nullable<string>;
  /** The median forward P/E of the peers, their count and the forward P/E's premium over it; set only when the own history is missing. */
  peerForwardPeMedian?: Nullable<number>;
  peerCount?: Nullable<number>;
  peerPremiumPct?: Nullable<number>;
  /** The yardstick the valuation axis itself read: the own-history premium, or the peers when that is missing. */
  priceLens?: Nullable<'own_history' | 'peers'>;
}

/** How much of an ETF's top-10 look-through could be read: every holding scored, some not, or no holdings found. */
export type LookThroughStatus = 'complete' | 'partial' | 'unavailable';

/** Where the holdings came from: Yahoo `topHoldings`, or the issuer's published holdings file. */
export type LookThroughSource = 'yahoo' | 'issuer';

/**
 * One top holding of an ETF with the word the single-name rules gave it; `word` is null when it could not be scored or
 * is `cash` (a money-market line, outside both shares). `symbol` is the listing that was scored; `listedSymbol` is the
 * source's own symbol when that was a fund stub re-resolved to the company's equity listing (005930.KQ scored as
 * 005930.KS). Both optional fields are absent from responses older than the cash and re-resolution reading.
 */
export interface LookThroughHoldingDto {
  symbol: Nullable<string>;
  name: Nullable<string>;
  /** Percent of the fund (7.7 = 7.7%). */
  weightPct: number;
  word: Nullable<VerdictWord>;
  firedRuleId: Nullable<string>;
  cash?: boolean;
  listedSymbol?: Nullable<string>;
}

/**
 * The basis of an ETF verdict (issue #1324): the fund's top holdings, each scored by the single-name rules, and the
 * share of their weight reading BUY or better. Weights and shares are percents: `coveredWeightPct` is every listed
 * line, `cashWeightPct` the money-market lines among them, and the share is taken over the covered weight outside cash.
 * `unavailable` means no holdings were found, so the look-through was not applied and the word cannot reach BUY;
 * `note` says what is missing in words.
 */
export interface ScorecardLookThroughDto {
  status: LookThroughStatus;
  source: Nullable<LookThroughSource>;
  asOf: Nullable<string>;
  coveredWeightPct: number;
  buyWeightPct: number;
  buyWeightSharePct: Nullable<number>;
  buyWeightSharePctRequired: number;
  holdings: LookThroughHoldingDto[];
  note: Nullable<string>;
  cashWeightPct?: number;
}

/**
 * One symbol's readings and the verdict word they map to (spec 726 US2, rules v3). There is no composite
 * number: Business, the price tag and the timing note stay separate and the word comes from a published rule table.
 */
export interface ScorecardDto {
  symbol: string;
  generatedAt: string;
  formulaVersion: number;
  structure: ScorecardStructureAxis;
  fundamentals: ScorecardFundamentalsAxis;
  crowding: ScorecardCrowdingAxis;
  valuation: ScorecardValuationAxis;
  verdict: VerdictDto;
  /** Set for an ETF only: the top holdings its word was read through. Absent from older API builds. */
  lookThrough?: Nullable<ScorecardLookThroughDto>;
  /** The three readings the word comes from, side by side (rules v3). Business and the price tag are absent for a fund. */
  business?: Nullable<ScorecardBusinessAxis>;
  priceTag?: Nullable<ScorecardPriceTagAxis>;
  timing?: Nullable<ScorecardTimingAxis>;
}

/** One of the three readings as the verdict block shows it beside the others. */
export interface ScorecardReadingView {
  key: 'business' | 'priceTag' | 'timing';
  label: string;
  value: string;
  detail: string;
  /** Whether the reading is a point for the word, a point against it, a note, or has nothing to read. */
  tone: 'positive' | 'negative' | 'neutral' | 'unread';
}

/** One fact behind an axis, already formatted for display. */
export interface ScorecardFact {
  label: string;
  value: string;
}

/** One axis as the drill-down shows it: a headline value, the facts behind it and any notes. */
export interface ScorecardAxisView {
  axis: ScorecardAxisName;
  label: string;
  summary: string;
  facts: ScorecardFact[];
  notes: string[];
}

/** One rule as a step of the audit trail: its place in the order, then the rule as the rule table shows it. */
export interface VerdictTrailStep extends VerdictRuleView {
  number: number;
}

/** One condition as the rule table shows it. */
export interface VerdictConditionView {
  text: string;
  actual: string;
  met: boolean;
}

/** One rule as the rule table shows it. */
export interface VerdictRuleView {
  id: string;
  word: VerdictWord;
  description: string;
  matched: boolean;
  fired: boolean;
  conditions: VerdictConditionView[];
}

/**
 * One look-through holding as the basis shows it. `cash` rows carry no word and show the cash tag in its place;
 * `listedAs` is the source's own symbol when the holding was scored under another listing.
 */
export interface LookThroughHoldingView {
  label: string;
  name: Nullable<string>;
  weight: string;
  word: VerdictWord;
  scored: boolean;
  cash: boolean;
  listedAs: Nullable<string>;
}

/** An ETF's look-through basis as the drill-down shows it; `degraded` when it is not the full top 10 read. */
export interface LookThroughView {
  headline: string;
  sourceLine: Nullable<string>;
  degraded: boolean;
  note: Nullable<string>;
  holdings: LookThroughHoldingView[];
}
