import {type TagVariant} from '@lifekit-hq/ui';

import {
  type LookThroughSource,
  type ScorecardAxisName,
  type ScorecardBusinessAxis,
  type ScorecardGapReason,
  type ScorecardPriceTagAxis,
  type ScorecardReadingView,
  type ScorecardTimingAxis,
  type VerdictAxis,
  type VerdictOperator,
  type VerdictStructureBasis,
  type VerdictWord,
} from '../../models/scorecard/scorecard.model';

export const VERDICT_WORD_LABEL: Readonly<Record<VerdictWord, string>> = {
  StrongBuy: 'STRONG BUY',
  Buy: 'BUY',
  Wait: 'WAIT',
  Avoid: 'AVOID',
  NotScored: 'NOT SCORED',
};

export const VERDICT_WORD_VARIANT: Readonly<Record<VerdictWord, TagVariant>> = {
  StrongBuy: 'success',
  Buy: 'success',
  Wait: 'neutral',
  Avoid: 'error',
  NotScored: 'neutral',
};

/**
 * What a missing verdict says (issue #1414). `line` is the one-line reason; `hint` is the second line the
 * empty state needs and the chip's hover text. A reason, never an instruction to trade.
 */
export const SCORECARD_GAP_COPY: Readonly<
  Record<ScorecardGapReason, {line: string; hint: string; retryable: boolean}>
> = {
  no_role: {
    line: 'No verdict for your role.',
    hint: 'Research verdicts are shown to the account owner.',
    retryable: false,
  },
  outside_universe: {
    line: 'Outside the scoring universe (crypto / fund type).',
    hint: 'The verdict scores listed single stocks, so this holding has none.',
    retryable: false,
  },
  unreadable: {
    line: 'The verdict could not be read, retry.',
    hint: 'The rest of the page is unaffected.',
    retryable: true,
  },
};

/** The chip's stand-in where there is no word to show. */
export const SCORECARD_GAP_DASH = '—';

export const VERDICT_AXIS_LABEL: Readonly<Record<ScorecardAxisName, string>> = {
  Business: 'Business',
  PriceTag: 'Price tag',
  Timing: 'Timing',
  Universe: 'Universe',
  LookThrough: 'Look-through',
  Structure: 'Structure',
  Fundamentals: 'Fundamentals',
  Crowding: 'Crowding',
  Valuation: 'Valuation',
};

/**
 * What a condition on each reading tests, as the rule table names it, where the condition carries no subject of its own.
 * A fund's look-through conditions name their share in their subject, so `LookThrough` here claims neither share.
 */
export const VERDICT_CONDITION_SUBJECT: Readonly<Record<VerdictAxis, string>> = {
  Business: 'Business',
  PriceTag: 'Price tag',
  Timing: 'Timing note',
  Universe: 'Universe',
  LookThrough: 'Look-through share',
};

/** Unit appended to a condition's threshold and value, per reading. */
export const VERDICT_CONDITION_UNIT: Readonly<Record<VerdictAxis, string>> = {
  Business: '',
  PriceTag: '',
  Timing: '',
  Universe: '',
  LookThrough: '%',
};

export const VERDICT_OPERATOR_LABEL: Readonly<Record<VerdictOperator, string>> = {
  LessThan: '<',
  GreaterThan: '>',
  AtLeast: '≥',
  AtMost: '≤',
  Is: 'is',
  IsNot: 'is not',
  IsOneOf: 'is',
  IsMissing: 'is missing',
};

export const VERDICT_STRUCTURE_BASIS_NOTE: Readonly<Record<VerdictStructureBasis, string>> = {
  adjusted: 'The timing note reads the regime-adjusted trend score.',
  raw: 'No market regime reading, so the timing note reads the raw trend score.',
};

/** Shown where an axis or a value has nothing to read. */
export const SCORECARD_MISSING = 'missing';
export const SCORECARD_NOT_SCORED = 'Not scored';
export const SCORECARD_UNKNOWN = 'Unknown';
export const SCORECARD_NOT_APPLICABLE = 'Not applicable: not a single equity';
export const SCORECARD_STALE_NOTE = 'Price or multiples are stale.';
export const SCORECARD_SCORE_OUT_OF = 100;

/** The tick beside a rule condition: met, or not met (including a missing axis). */
export const VERDICT_CONDITION_MET_CLASS = 'bg-gain';
export const VERDICT_CONDITION_UNMET_CLASS = 'bg-border-strong';

/** The label beside the word: it reads a position the owner does not yet hold (spec 726 US2). */
export const VERDICT_FOR_NEW_MONEY = 'for new money';
/** The fixed line on a held position: the word never drives a sale or an add. */
export const VERDICT_HELD_LINE =
  'You hold this. Holding follows your thesis and its kill-switch, never the word.';
export const VERDICT_TURNS_BUY_PREFIX = 'Turns BUY when';
/** The row line on a held position: a statement about the word, never an invitation to add. */
export const VERDICT_HELD_ROW_PREFIX = 'The word reads BUY when';

export const LOOK_THROUGH_TITLE = 'Look-through of the top 10 holdings';
export const LOOK_THROUGH_SOURCE_LABEL: Readonly<Record<LookThroughSource, string>> = {
  yahoo: 'Yahoo Finance',
  issuer: 'Issuer holdings file',
};
/** Shown for a holding the single-name rules could not score (no symbol, or its scorecard could not be read). */
export const LOOK_THROUGH_UNSCORED = 'Not scored';
export const LOOK_THROUGH_UNLISTED = 'Unlisted line';
export const LOOK_THROUGH_UNAVAILABLE = 'No holdings found: the look-through was not applied.';
/** Shown in a money-market line's word place: it is cash, outside both shares, not a holding that failed to score. */
export const LOOK_THROUGH_CASH = 'CASH';
/** Shown in place of the share when every listed line is cash: there is no weight outside cash to divide by. */
export const LOOK_THROUGH_ONLY_CASH =
  'Every listed holding is cash: there is nothing to look through to.';
/** Holdings at or above this count are a full top-10 list; fewer, and the share is over the listed weight. */
export const LOOK_THROUGH_TOP_COUNT = 10;

/** The three readings the word comes from, labelled as the verdict block shows them side by side. */
export const READING_LABEL: Readonly<Record<ScorecardReadingView['key'], string>> = {
  business: 'Business',
  priceTag: 'Price tag',
  timing: 'Timing',
};
export const READING_NOT_READ = 'Not read';
export const READING_BUSINESS_SUFFIX = ' / 100';
export const READING_TIMING_DECIDES_NOTHING = 'A timing note decides no word.';
export const READING_BUSINESS_CAP_NOTE: Readonly<
  Record<NonNullable<ScorecardBusinessAxis['capReason']>, string>
> = {
  strength_failed: 'Held below 50: the Strength check failed.',
  cash_burn_no_profit: 'Held below 50: it burns cash with no profit.',
};
export const READING_PRICE_TAG_BASIS: Readonly<Record<ScorecardPriceTagAxis['basis'], string>> = {
  dcf_and_peers: 'DCF and peer comparison',
  dcf_only: 'DCF only',
  peers_only: 'Peer comparison only',
  own_history: 'Own P/E history',
  none: 'Nothing read',
};
export const READING_PRICE_TAG_MEANING = "The price against the business's fair value.";
export const READING_TIMING_LABEL: Readonly<Record<ScorecardTimingAxis['note'], string>> = {
  falling: 'Falling',
  stretched: 'Stretched',
  steady: 'Steady',
  unread: 'Not read',
};
