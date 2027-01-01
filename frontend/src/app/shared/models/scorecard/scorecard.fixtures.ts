import {type Nullable} from '@lifekit-hq/ui';

import {
  type LookThroughHoldingDto,
  type ScorecardBusinessCheck,
  type ScorecardDto,
  type ScorecardLookThroughDto,
  type VerdictConditionDto,
  type VerdictDto,
  type VerdictRuleDto,
} from './scorecard.model';

const HOLDING_COUNT = 10;
const HOLDING_WEIGHT_PCT = 10;
const BUY_HOLDING_COUNT = 6;
const FULL_CHECK_SCORE = 100;
const PROFIT_CHECK_SCORE = 92;
const GROWTH_CHECK_SCORE = 90;
const DILUTION_CHECK_SCORE = 60;

/** Spec fixtures for the scorecard drill-down (spec 726 US2); never imported by app code. */
export class ScorecardFixtures {
  /** A sound business at a rich price: Business 85, price 260 against fair value 140 to 170, a stretched trend. The word is WAIT. */
  public static scorecard(overrides: Partial<ScorecardDto> = {}): ScorecardDto {
    return {
      symbol: 'NVDA',
      generatedAt: '2026-10-15T09:00:00Z',
      formulaVersion: 2,
      structure: {
        rawScore: 92,
        adjustedScore: 88,
        adjustmentPoints: -4,
        regimeRationale: ['risk_off_haircut'],
        volatilityRegime: 'elevated',
        ratesRegime: 'rising',
        regimeAsOf: '2026-10-14T00:00:00Z',
        rsByWindow: {'63': 0.18, '21': 0.07},
        returnByWindow: {'21': 0.11, '63': null},
        extensionFromMa50: 0.24,
        todayZScore: 1.234,
        volumeRatio: 1.8,
        sectorRank: 2,
        sectorRankDelta: 3,
        distanceFrom63dHigh: -0.02,
        notEvaluableReasons: [],
      },
      fundamentals: {
        score: 80,
        revenueYoy: 0.62,
        grossMarginLatest: 0.751,
        grossMarginTrend: 0.012,
        epsYoy: 0.8,
        basis: 'quarterly_yoy',
        notEvaluableReasons: [],
      },
      crowding: {
        class: 'Extended',
        extensionFromMa50: 0.24,
        volumeRatio: 1.8,
        earlyExtensionThreshold: 0.05,
        extendedExtensionThreshold: 0.2,
        extendedVolumeRatioThreshold: 1.5,
        notEvaluableReason: null,
      },
      valuation: {
        notApplicable: false,
        trailingPe: 31,
        trailingPeFiveYearAvg: 24,
        historyWindowYears: 5,
        premiumPct: 29.2,
        forwardPe: 26.4,
        price: 120,
        consensusTarget: 138,
        impliedUpsidePct: 15,
        currency: 'USD',
        isStale: false,
        notEvaluableReason: null,
      },
      business: {
        score: 85,
        yearsRead: 3,
        capReason: null,
        unreadReason: null,
        checks: [
          ScorecardFixtures.check(
            'profit',
            PROFIT_CHECK_SCORE,
            'operating margin 41% over 3 year(s)'
          ),
          ScorecardFixtures.check(
            'return',
            FULL_CHECK_SCORE,
            'return on invested capital 33% averaged over 3 year(s)'
          ),
          ScorecardFixtures.check(
            'growth',
            GROWTH_CHECK_SCORE,
            'revenue growth 38% a year over 2 years'
          ),
          ScorecardFixtures.check('strength', FULL_CHECK_SCORE, 'net cash'),
          ScorecardFixtures.check(
            'dilution',
            DILUTION_CHECK_SCORE,
            'diluted share count changed 1% a year over 2 years'
          ),
        ],
      },
      priceTag: {
        class: 'Rich',
        basis: 'dcf_and_peers',
        price: 260,
        fairLow: 140,
        fairHigh: 170,
        dcfLow: 140,
        dcfHigh: 170,
        peerValue: 150,
        ownHistoryPremiumPct: 29.2,
        turnsBuyBelow: 204,
        currency: 'USD',
        reason: 'price 260 against fair value 140 to 170 from the DCF and the peer comparison',
      },
      timing: {
        score: 88,
        crowding: 'Extended',
        note: 'stretched',
        reason: 'The trend score is 88 and the price is stretched: crowding is Extended.',
      },
      verdict: {
        word: 'Wait',
        rulesVersion: 3,
        firedRuleId: 'rich',
        structureBasis: 'adjusted',
        waitReason: 'rich',
        waitReasonLabel: 'Price is rich',
        priceLens: 'dcf_and_peers',
        rules: [
          ScorecardFixtures.rule('outside_universe', 'NotScored', false, [
            ScorecardFixtures.condition('Universe', 'Is', 'not_applicable', 'applicable', false),
          ]),
          ScorecardFixtures.rule('no_axis_data', 'NotScored', false, [
            ScorecardFixtures.condition('Business', 'IsMissing', null, '85', false),
            ScorecardFixtures.condition('PriceTag', 'Is', 'Unread', 'Rich', false),
            ScorecardFixtures.condition('Timing', 'IsMissing', null, '88', false),
          ]),
          ScorecardFixtures.rule('weak_business', 'Avoid', false, [
            ScorecardFixtures.condition('Business', 'LessThan', '30', '85', false),
          ]),
          ScorecardFixtures.rule('business_unread', 'Wait', false, [
            ScorecardFixtures.condition('Business', 'IsMissing', null, '85', false),
          ]),
          ScorecardFixtures.rule('business_middling', 'Wait', false, [
            ScorecardFixtures.condition('Business', 'AtLeast', '30', '85', true),
            ScorecardFixtures.condition('Business', 'LessThan', '50', '85', false),
          ]),
          ScorecardFixtures.rule('price_unread', 'Wait', false, [
            ScorecardFixtures.condition('PriceTag', 'Is', 'Unread', 'Rich', false),
          ]),
          ScorecardFixtures.rule(
            'rich',
            'Wait',
            true,
            [ScorecardFixtures.condition('PriceTag', 'Is', 'Rich', 'Rich', true)],
            true
          ),
          ScorecardFixtures.rule('strong_buy', 'StrongBuy', false, [
            ScorecardFixtures.condition('Business', 'AtLeast', '70', '85', true),
            ScorecardFixtures.condition('PriceTag', 'Is', 'Cheap', 'Rich', false),
          ]),
          ScorecardFixtures.rule('buy', 'Buy', false, [
            ScorecardFixtures.condition('Business', 'AtLeast', '50', '85', true),
            ScorecardFixtures.condition('PriceTag', 'IsOneOf', 'Cheap|Fair', 'Rich', false),
          ]),
          ScorecardFixtures.rule('otherwise', 'Wait', true, []),
        ],
        reasons: [
          {
            axis: 'Business',
            status: 'Pass',
            text: 'Business 85 clears the BUY bar of 50 and the STRONG BUY bar of 70.',
            decisive: false,
          },
          {
            axis: 'PriceTag',
            status: 'Fail',
            text: 'Price tag Rich: price 260 against fair value 140 to 170 from the DCF and the peer comparison.',
            decisive: true,
          },
          {
            axis: 'Timing',
            status: 'NotApplicable',
            text: 'Timing: The trend score is 88 and the price is stretched: crowding is Extended. A timing note decides no word.',
            decisive: false,
          },
        ],
        turnsBuyWhen: 'the price falls below 204 (reads 260)',
      },
      ...overrides,
    };
  }

  /** An ETF read by look-through: BUY on a sound fund chart and 60% of the top-10 weight reading BUY or better. */
  public static etf(overrides: Partial<ScorecardDto> = {}): ScorecardDto {
    const base = ScorecardFixtures.scorecard();
    return {
      ...base,
      symbol: 'SPY',
      fundamentals: {...base.fundamentals, score: null, revenueYoy: null, grossMarginLatest: null},
      valuation: {...base.valuation, notApplicable: true, trailingPe: null, premiumPct: null},
      business: null,
      priceTag: null,
      timing: {
        score: 88,
        crowding: 'Normal',
        note: 'steady',
        reason: 'The trend score is 88: no timing warning.',
      },
      verdict: {
        word: 'Buy',
        rulesVersion: 2,
        firedRuleId: 'etf_buy',
        structureBasis: 'adjusted',
        rules: [
          ScorecardFixtures.rule('etf_no_data', 'NotScored', false, [
            ScorecardFixtures.condition('Timing', 'IsMissing', null, '88', false),
            ScorecardFixtures.condition('LookThrough', 'IsMissing', null, '60', false),
          ]),
          ScorecardFixtures.rule('etf_avoid', 'Avoid', false, [
            ScorecardFixtures.condition('LookThrough', 'GreaterThan', '50', '10', false),
          ]),
          ScorecardFixtures.rule(
            'etf_buy',
            'Buy',
            true,
            [ScorecardFixtures.condition('LookThrough', 'GreaterThan', '50', '60', true)],
            true
          ),
          ScorecardFixtures.rule('etf_otherwise', 'Wait', true, []),
        ],
        reasons: [
          {
            axis: 'LookThrough',
            status: 'Pass',
            text: '60% of the top 10 weight reads BUY or better, above the 50% BUY needs.',
            decisive: true,
          },
          {
            axis: 'Timing',
            status: 'NotApplicable',
            text: 'Fund timing: The trend score is 88: no timing warning. A timing note decides no word.',
            decisive: false,
          },
        ],
        turnsBuyWhen: null,
      },
      lookThrough: ScorecardFixtures.lookThrough(),
      ...overrides,
    };
  }

  /** A complete look-through: ten holdings of 10% each, the first six reading BUY. */
  public static lookThrough(
    overrides: Partial<ScorecardLookThroughDto> = {}
  ): ScorecardLookThroughDto {
    const holdings: LookThroughHoldingDto[] = Array.from({length: HOLDING_COUNT}, (_, index) => ({
      symbol: `H${index + 1}`,
      name: `Holding ${index + 1}`,
      weightPct: HOLDING_WEIGHT_PCT,
      word: index < BUY_HOLDING_COUNT ? 'Buy' : 'Wait',
      firedRuleId: index < BUY_HOLDING_COUNT ? 'buy' : 'otherwise',
    }));
    return {
      status: 'complete',
      source: 'yahoo',
      asOf: '2026-11-14T08:00:00Z',
      coveredWeightPct: 100,
      buyWeightPct: 60,
      buyWeightSharePct: 60,
      buyWeightSharePctRequired: 50,
      holdings,
      note: null,
      ...overrides,
    };
  }

  /**
   * The Roundhill Memory ETF (DRAM) as Yahoo's topHoldings listed it on 2026-12-31: Samsung Electronics and SK hynix
   * under KOSDAQ fund stubs (005930.KQ, 000660.KQ) re-resolved to their KSE equity listings, and the First American
   * Government Obligations money-market line as cash. Only three holdings were listed.
   */
  public static dramLookThrough(): ScorecardLookThroughDto {
    return {
      status: 'partial',
      source: 'yahoo',
      asOf: '2026-12-31T08:00:00Z',
      coveredWeightPct: 43.24,
      buyWeightPct: 0,
      buyWeightSharePct: 0,
      buyWeightSharePctRequired: 50,
      cashWeightPct: 9.57,
      holdings: [
        {
          symbol: '005930.KS',
          name: 'Samsung Electronics Co Ltd',
          weightPct: 18.21,
          word: 'Wait',
          firedRuleId: 'otherwise',
          cash: false,
          listedSymbol: '005930.KQ',
        },
        {
          symbol: '000660.KS',
          name: 'SK hynix Inc',
          weightPct: 15.46,
          word: 'Wait',
          firedRuleId: 'otherwise',
          cash: false,
          listedSymbol: '000660.KQ',
        },
        {
          symbol: 'FGXXX',
          name: 'First American Government Obligs X',
          weightPct: 9.57,
          word: null,
          firedRuleId: null,
          cash: true,
          listedSymbol: null,
        },
      ],
      note: 'Only 3 holdings were listed.',
    };
  }

  public static check(
    id: ScorecardBusinessCheck['id'],
    score: number,
    detail: string
  ): ScorecardBusinessCheck {
    return {id, state: 'Scored', score, failed: false, detail, inputs: {}};
  }

  public static rule(
    id: string,
    word: VerdictRuleDto['word'],
    matched: boolean,
    conditions: VerdictConditionDto[],
    fired = false
  ): VerdictRuleDto {
    return {id, word, description: `Rule ${id}.`, matched, fired, conditions};
  }

  public static condition(
    axis: VerdictConditionDto['axis'],
    operator: VerdictConditionDto['operator'],
    threshold: Nullable<string>,
    actual: Nullable<string>,
    met: boolean
  ): VerdictConditionDto {
    return {axis, operator, threshold, actual, met};
  }

  /**
   * The verdict with each named rule's conditions carrying the subject the API sends for them. The subject words live in
   * the specs: the design drift scan reads a `top-10` in this file's strings as a Tailwind spacing class.
   */
  public static withSubjects(
    verdict: VerdictDto,
    subjects: Readonly<Record<string, string>>
  ): VerdictDto {
    return {
      ...verdict,
      rules: verdict.rules.map(rule => {
        const subject = subjects[rule.id];
        return subject === undefined
          ? rule
          : {...rule, conditions: rule.conditions.map(c => ({...c, subject}))};
      }),
    };
  }
}
