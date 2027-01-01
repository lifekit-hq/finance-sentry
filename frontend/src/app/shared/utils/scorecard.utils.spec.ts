import {describe, expect, it} from 'vitest';

import {
  SCORECARD_MISSING,
  SCORECARD_NOT_APPLICABLE,
  SCORECARD_NOT_SCORED,
  SCORECARD_STALE_NOTE,
  SCORECARD_UNKNOWN,
} from '../constants/scorecard/scorecard.constants';
import {ScorecardFixtures} from '../models/scorecard/scorecard.fixtures';
import {type ScorecardAxisView, type ScorecardDto} from '../models/scorecard/scorecard.model';
import {ScorecardUtils} from './scorecard.utils';

const card = ScorecardFixtures.scorecard();

function axis(scorecard: ScorecardDto, name: ScorecardAxisView['axis']): ScorecardAxisView {
  const found = ScorecardUtils.axes(scorecard).find(a => a.axis === name);
  if (!found) {
    throw new Error(`no ${name} axis`);
  }
  return found;
}

function facts(view: ScorecardAxisView): Record<string, string> {
  return Object.fromEntries(view.facts.map(f => [f.label, f.value]));
}

function lines(view: ScorecardAxisView): string[] {
  return view.facts.map(f => `${f.label}: ${f.value}`);
}

describe('ScorecardUtils.axes', () => {
  it('puts the three readings the word comes from before the facts behind them', () => {
    expect(ScorecardUtils.axes(card).map(a => a.axis)).toEqual([
      'Business',
      'PriceTag',
      'Timing',
      'Structure',
      'Fundamentals',
      'Crowding',
      'Valuation',
    ]);
  });

  it('reads the adjusted structure score beside the raw one, with every fact behind it', () => {
    const structure = axis(card, 'Structure');

    expect(structure.summary).toBe('88 / 100 (raw 92)');
    expect(lines(structure)).toEqual([
      'Raw score: 92',
      'Regime adjustment: -4 pts',
      'Regime: volatility elevated, rates rising',
      'Return 21d: +11.0%',
      'Relative strength 21d: +7.0%',
      'Relative strength 63d: +18.0%',
      'Extension from 50-day MA: +24.0%',
      'Volume vs average: 1.80x',
      'Today z-score: 1.23',
      'Sector rank: #2 (+3)',
      'From 63-day high: -2.0%',
    ]);
    expect(structure.notes).toEqual(['risk off haircut']);
  });

  it('sorts the windows by trading days and drops a window with no value', () => {
    const labels = axis(card, 'Structure').facts.map(f => f.label);

    expect(labels).not.toContain('Return 63d');
    expect(labels.indexOf('Relative strength 21d')).toBeLessThan(
      labels.indexOf('Relative strength 63d')
    );
  });

  it('shows no raw suffix and no adjustment when the regime moved nothing', () => {
    const structure = axis(
      ScorecardFixtures.scorecard({
        structure: {
          ...card.structure,
          rawScore: 75,
          adjustedScore: 75,
          adjustmentPoints: 0,
          volatilityRegime: null,
          ratesRegime: null,
          sectorRankDelta: null,
          regimeRationale: ['no_regime_data'],
        },
      }),
      'Structure'
    );

    expect(structure.summary).toBe('75 / 100');
    expect(facts(structure)['Regime adjustment']).toBeUndefined();
    expect(facts(structure)['Regime']).toBeUndefined();
    expect(facts(structure)['Sector rank']).toBe('#2');
    expect(structure.notes).toEqual(['no regime data']);
  });

  it('names a single regime reading on its own', () => {
    const structure = axis(
      ScorecardFixtures.scorecard({
        structure: {...card.structure, volatilityRegime: null, sectorRank: null},
      }),
      'Structure'
    );

    expect(facts(structure)['Regime']).toBe('rates rising');
    expect(facts(structure)['Sector rank']).toBeUndefined();
  });

  it('reads a missing structure score as not scored, with the reasons as notes', () => {
    const structure = axis(
      ScorecardFixtures.scorecard({
        structure: {
          ...card.structure,
          rawScore: null,
          adjustedScore: null,
          adjustmentPoints: 0,
          regimeRationale: [],
          rsByWindow: {},
          returnByWindow: {},
          extensionFromMa50: null,
          todayZScore: null,
          volumeRatio: null,
          distanceFrom63dHigh: null,
          notEvaluableReasons: ['no_price_history'],
        },
      }),
      'Structure'
    );

    expect(structure.summary).toBe(SCORECARD_NOT_SCORED);
    expect(facts(structure)['Raw score']).toBeUndefined();
    expect(structure.notes).toEqual(['no price history']);
  });

  it('reads fundamentals as a score with the facts it read', () => {
    const fundamentals = axis(card, 'Fundamentals');

    expect(fundamentals.summary).toBe('80 / 100');
    expect(lines(fundamentals)).toEqual([
      'Revenue YoY: +62.0%',
      'Gross margin: 75.1%',
      'Gross margin trend: +1.2 pp',
      'EPS YoY: +80.0%',
      'Basis: quarterly yoy',
    ]);
    expect(fundamentals.notes).toEqual([]);
  });

  it('reads missing fundamentals as not scored and drops the empty facts', () => {
    const fundamentals = axis(
      ScorecardFixtures.scorecard({
        fundamentals: {
          score: null,
          revenueYoy: null,
          grossMarginLatest: null,
          grossMarginTrend: null,
          epsYoy: null,
          basis: '',
          notEvaluableReasons: ['no_fundamentals'],
        },
      }),
      'Fundamentals'
    );

    expect(fundamentals.summary).toBe(SCORECARD_NOT_SCORED);
    expect(fundamentals.facts).toEqual([]);
    expect(fundamentals.notes).toEqual(['no fundamentals']);
  });

  it('labels EPS growth read from fiscal years when the quarters could not resolve it', () => {
    const fundamentals = axis(
      ScorecardFixtures.scorecard({
        fundamentals: {...card.fundamentals, epsYoy: 0.5, epsYoyBasis: 'annual_fallback'},
      }),
      'Fundamentals'
    );

    expect(facts(fundamentals)['EPS YoY (fiscal year)']).toBe('+50.0%');
    expect(facts(fundamentals)['EPS YoY']).toBeUndefined();
  });

  it('reads a null basis as no basis fact', () => {
    const fundamentals = axis(
      ScorecardFixtures.scorecard({fundamentals: {...card.fundamentals, basis: null}}),
      'Fundamentals'
    );

    expect(facts(fundamentals)['Basis']).toBeUndefined();
  });

  it('reads crowding as its class with the thresholds that classify it', () => {
    const crowding = axis(card, 'Crowding');

    expect(crowding.summary).toBe('Extended');
    expect(lines(crowding)).toEqual([
      'Extension from 50-day MA: +24.0%',
      'Volume vs average: 1.80x',
      'Early at or below: 5.0%',
      'Extended at or above: 20.0% with volume 1.50x',
    ]);
    expect(crowding.notes).toEqual([]);
  });

  it('reads an unclassified crowding axis as unknown, not Normal', () => {
    const crowding = axis(
      ScorecardFixtures.scorecard({
        crowding: {
          ...card.crowding,
          class: null,
          extensionFromMa50: null,
          volumeRatio: null,
          notEvaluableReason: 'no_extension',
        },
      }),
      'Crowding'
    );

    expect(crowding.summary).toBe(SCORECARD_UNKNOWN);
    expect(crowding.notes).toEqual(['no extension']);
  });

  it('reads valuation as the P/E premium to its own average with the raw facts', () => {
    const valuation = axis(card, 'Valuation');

    expect(valuation.summary).toBe('P/E +29.2% vs its own average');
    expect(lines(valuation)).toEqual([
      'Trailing P/E: 31.0',
      'Own 5-year average P/E: 24.0',
      'Forward P/E: 26.4',
      'Price: $120.00',
      'Consensus target: $138.00',
      'Implied upside: +15.0%',
    ]);
    expect(valuation.notes).toEqual([]);
  });

  it('reads the forward P/E against peers when the own history is missing', () => {
    const valuation = axis(
      ScorecardFixtures.scorecard({
        valuation: {
          ...card.valuation,
          premiumPct: null,
          peerForwardPeMedian: 32,
          peerCount: 3,
          peerPremiumPct: -17.5,
          priceLens: 'peers',
        },
      }),
      'Valuation'
    );

    expect(valuation.summary).toBe('Forward P/E -17.5% vs peers');
    expect(facts(valuation)['Peer median forward P/E (3 peers)']).toBe('32.0');
  });

  it('reads an unknown premium as unknown, with the reason and the stale note first', () => {
    const valuation = axis(
      ScorecardFixtures.scorecard({
        valuation: {
          ...card.valuation,
          trailingPeFiveYearAvg: null,
          historyWindowYears: null,
          premiumPct: null,
          price: null,
          consensusTarget: null,
          impliedUpsidePct: null,
          isStale: true,
          notEvaluableReason: 'no_five_year_average',
        },
      }),
      'Valuation'
    );

    expect(valuation.summary).toBe(SCORECARD_UNKNOWN);
    expect(facts(valuation)).toEqual({'Trailing P/E': '31.0', 'Forward P/E': '26.4'});
    expect(valuation.notes).toEqual([SCORECARD_STALE_NOTE, 'no five year average']);
  });

  it('labels the average without a window when the history window is unknown', () => {
    const valuation = axis(
      ScorecardFixtures.scorecard({valuation: {...card.valuation, historyWindowYears: null}}),
      'Valuation'
    );

    expect(facts(valuation)['Own average P/E']).toBe('24.0');
  });

  it('reads a not-applicable valuation as outside the universe with no facts', () => {
    const valuation = axis(
      ScorecardFixtures.scorecard({valuation: {...card.valuation, notApplicable: true}}),
      'Valuation'
    );

    expect(valuation.summary).toBe(SCORECARD_NOT_APPLICABLE);
    expect(valuation.facts).toEqual([]);
    expect(valuation.notes).toEqual([]);
  });
});

describe('ScorecardUtils.rules', () => {
  const rules = ScorecardUtils.rules(card.verdict);

  it('keeps the whole table in order with the fired and matched flags', () => {
    expect(rules.map(r => r.id)).toEqual(card.verdict.rules.map(r => r.id));
    expect(rules.filter(r => r.fired).map(r => r.id)).toEqual(['rich']);
    expect(rules.find(r => r.id === 'buy')?.matched).toBe(false);
  });

  it('writes a comparison with its subject, operator, threshold and the value it read', () => {
    expect(rules.find(r => r.id === 'weak_business')?.conditions).toEqual([
      {text: 'Business < 30', actual: '85', met: false},
    ]);
  });

  it('writes a token condition in words', () => {
    expect(rules.find(r => r.id === 'outside_universe')?.conditions).toEqual([
      {text: 'Universe is not applicable', actual: 'applicable', met: false},
    ]);
  });

  it('writes the price tag test as a class, and a list of classes as "or"', () => {
    expect(rules.find(r => r.id === 'rich')?.conditions).toEqual([
      {text: 'Price tag is Rich', actual: 'Rich', met: true},
    ]);
    expect(rules.find(r => r.id === 'buy')?.conditions[1]).toEqual({
      text: 'Price tag is Cheap or Fair',
      actual: 'Rich',
      met: false,
    });
  });

  it('writes a missing-reading test without a threshold', () => {
    expect(rules.find(r => r.id === 'business_unread')?.conditions).toEqual([
      {text: 'Business is missing', actual: '85', met: false},
    ]);
  });

  it('reads a missing value as missing', () => {
    const [view] = ScorecardUtils.rules({
      ...card.verdict,
      rules: [
        ScorecardFixtures.rule('strong_buy', 'StrongBuy', false, [
          ScorecardFixtures.condition('Business', 'AtLeast', '70', null, false),
          ScorecardFixtures.condition('PriceTag', 'IsNot', 'Rich', null, false),
        ]),
      ],
    });

    expect(view.conditions.map(c => c.actual)).toEqual([SCORECARD_MISSING, SCORECARD_MISSING]);
    expect(view.conditions[1].text).toBe('Price tag is not Rich');
  });
});

describe('ScorecardUtils.readings', () => {
  it('lists Business, the price tag and the timing note side by side', () => {
    expect(ScorecardUtils.readings(card).map(r => [r.key, r.value, r.tone])).toEqual([
      ['business', '85 / 100', 'positive'],
      ['priceTag', 'Rich', 'negative'],
      ['timing', 'Stretched', 'neutral'],
    ]);
  });

  it('says a timing note decides no word', () => {
    const timing = ScorecardUtils.readings(card).find(r => r.key === 'timing');

    expect(timing?.detail).toContain('A timing note decides no word.');
  });

  it('reads an unread Business as not read, with the reason', () => {
    const [business] = ScorecardUtils.readings(
      ScorecardFixtures.scorecard({
        business: {
          score: null,
          yearsRead: 3,
          capReason: null,
          unreadReason: 'only two checks could be read',
          checks: [],
        },
      })
    );

    expect(business).toMatchObject({
      value: 'Not read',
      detail: 'only two checks could be read',
      tone: 'unread',
    });
  });

  it('shows a fund with only its timing note', () => {
    expect(ScorecardUtils.readings(ScorecardFixtures.etf()).map(r => r.key)).toEqual(['timing']);
  });

  it('names the cap that held Business below the BUY bar', () => {
    if (!card.business) {
      throw new Error('the fixture reads Business');
    }
    const [business] = ScorecardUtils.readings(
      ScorecardFixtures.scorecard({
        business: {...card.business, score: 45, capReason: 'strength_failed'},
      })
    );

    expect(business.detail).toBe('Held below 50: the Strength check failed.');
    expect(business.tone).toBe('negative');
  });
});

describe('ScorecardUtils.trail', () => {
  it('numbers the rules in the order they are tried, down to the one that fired', () => {
    const trail = ScorecardUtils.trail(card.verdict);

    expect(trail.map(s => [s.number, s.id, s.fired])).toEqual([
      [1, 'outside_universe', false],
      [2, 'no_axis_data', false],
      [3, 'weak_business', false],
      [4, 'business_unread', false],
      [5, 'business_middling', false],
      [6, 'price_unread', false],
      [7, 'rich', true],
    ]);
  });

  it('drops the rules after the fired one: the first match decides, so they were never consulted', () => {
    expect(ScorecardUtils.trail(card.verdict).map(s => s.id)).not.toContain('buy');
  });

  it('reads each step like the rule table does, with the values the conditions read', () => {
    const weak = ScorecardUtils.trail(card.verdict)[2];

    expect(weak.conditions).toEqual([{text: 'Business < 30', actual: '85', met: false}]);
  });

  it('returns the whole table when it names no fired rule', () => {
    const trail = ScorecardUtils.trail({...card.verdict, firedRuleId: 'gone'});

    expect(trail).toHaveLength(card.verdict.rules.length);
    expect(trail.at(-1)?.number).toBe(card.verdict.rules.length);
  });
});

describe('ScorecardUtils.turnsBuyLine', () => {
  it('writes the bar as one sentence', () => {
    expect(ScorecardUtils.turnsBuyLine('structure reaches 50 (reads 40)')).toBe(
      'Turns BUY when structure reaches 50 (reads 40).'
    );
  });

  it('is null where the API names no bar', () => {
    expect(ScorecardUtils.turnsBuyLine(null)).toBeNull();
    expect(ScorecardUtils.turnsBuyLine('')).toBeNull();
  });
});

describe('ScorecardUtils.heldRowLine', () => {
  it('states what would change the word without the add-prompt phrasing', () => {
    const line = ScorecardUtils.heldRowLine('structure reaches 50 (reads 40)');

    expect(line).toBe('The word reads BUY when structure reaches 50 (reads 40).');
    expect(line).not.toContain('Turns BUY');
  });

  it('is null where the API names no bar', () => {
    expect(ScorecardUtils.heldRowLine(null)).toBeNull();
    expect(ScorecardUtils.heldRowLine('')).toBeNull();
  });
});

describe('ScorecardUtils.unreadable', () => {
  it('keeps the symbol with no word and the unreadable reason', () => {
    expect(ScorecardUtils.unreadable('NVDA')).toEqual({
      symbol: 'NVDA',
      word: null,
      firedRuleId: null,
      turnsBuyWhen: null,
      gapReason: 'unreadable',
    });
  });
});

describe('ScorecardUtils.firedRule', () => {
  it('returns the description of the rule that fired', () => {
    expect(ScorecardUtils.firedRule(card.verdict)).toBe('Rule rich.');
  });

  it('returns null when the table names no such rule', () => {
    expect(ScorecardUtils.firedRule({...card.verdict, firedRuleId: 'gone'})).toBeNull();
  });
});

describe('ScorecardUtils.signedPercent', () => {
  it('signs a positive fraction', () => {
    expect(ScorecardUtils.signedPercent(0.123)).toBe('+12.3%');
  });

  it('signs a negative fraction', () => {
    expect(ScorecardUtils.signedPercent(-0.05)).toBe('-5.0%');
  });

  it('leaves zero unsigned', () => {
    expect(ScorecardUtils.signedPercent(0)).toBe('0.0%');
    expect(ScorecardUtils.signedPercent(-0.0001)).toBe('0.0%');
  });

  it('returns null for a missing value', () => {
    expect(ScorecardUtils.signedPercent(null)).toBeNull();
  });
});

describe('ScorecardUtils.humanize', () => {
  it('turns a snake_case code into words', () => {
    expect(ScorecardUtils.humanize('no_regime_data')).toBe('no regime data');
  });

  it('leaves a plain word alone', () => {
    expect(ScorecardUtils.humanize('Extended')).toBe('Extended');
  });
});

describe('ScorecardUtils.lookThrough', () => {
  it('is null for a name that is not an ETF', () => {
    expect(ScorecardUtils.lookThrough(card)).toBeNull();
    expect(ScorecardUtils.lookThrough(ScorecardFixtures.etf({lookThrough: null}))).toBeNull();
  });

  it('reads the share against the bar, the source and each holding with its word', () => {
    const view = ScorecardUtils.lookThrough(ScorecardFixtures.etf());

    expect(view?.headline).toBe(
      '60% of the top 10 weight reads BUY or better · BUY needs more than 50%'
    );
    expect(view?.sourceLine).toBe('Yahoo Finance · the top 10 cover 100% of the fund');
    expect(view?.degraded).toBe(false);
    expect(view?.note).toBeNull();
    expect(view?.holdings).toHaveLength(10);
    expect(view?.holdings[0]).toEqual({
      label: 'H1',
      name: 'Holding 1',
      weight: '10%',
      word: 'Buy',
      scored: true,
      cash: false,
      listedAs: null,
    });
    expect(view?.holdings[9].word).toBe('Wait');
  });

  // The DRAM look-through as Yahoo listed it: two fund stubs re-resolved to their equity listings, a money-market
  // line, and three holdings in all, so the share is over the listed weight outside cash.
  it('words the share over the listed weight outside cash, and shows re-resolved and cash lines as such', () => {
    const view = ScorecardUtils.lookThrough(
      ScorecardFixtures.etf({lookThrough: ScorecardFixtures.dramLookThrough()})
    );

    expect(view?.headline).toBe(
      '0% of the listed weight outside cash reads BUY or better · BUY needs more than 50%'
    );
    expect(view?.holdings.map(h => [h.label, h.listedAs, h.cash, h.scored])).toEqual([
      ['005930.KS', '005930.KQ', false, true],
      ['000660.KS', '000660.KQ', false, true],
      ['FGXXX', null, true, false],
    ]);
  });

  it('says there is nothing to look through to when every listed line is cash', () => {
    const cash = ScorecardFixtures.dramLookThrough().holdings[2];
    const lookThrough = ScorecardFixtures.lookThrough({
      status: 'partial',
      coveredWeightPct: 9.57,
      cashWeightPct: 9.57,
      buyWeightSharePct: null,
      holdings: [cash],
    });

    expect(ScorecardUtils.lookThrough(ScorecardFixtures.etf({lookThrough}))?.headline).toBe(
      'Every listed holding is cash: there is nothing to look through to.'
    );
  });

  it('names the issuer file as the source when Yahoo listed none', () => {
    const view = ScorecardUtils.lookThrough(
      ScorecardFixtures.etf({lookThrough: ScorecardFixtures.lookThrough({source: 'issuer'})})
    );

    expect(view?.sourceLine).toContain('Issuer holdings file');
  });

  it('marks a partial look-through degraded and shows a holding that could not be scored as NOT SCORED', () => {
    const base = ScorecardFixtures.lookThrough();
    const lookThrough = ScorecardFixtures.lookThrough({
      status: 'partial',
      note: '1 of 10 listed holdings could not be scored and count against the fund.',
      holdings: [{...base.holdings[0], word: null, firedRuleId: null}, ...base.holdings.slice(1)],
    });

    const view = ScorecardUtils.lookThrough(ScorecardFixtures.etf({lookThrough}));

    expect(view?.degraded).toBe(true);
    expect(view?.note).toBe(
      '1 of 10 listed holdings could not be scored and count against the fund.'
    );
    expect(view?.holdings[0]).toMatchObject({word: 'NotScored', scored: false});
  });

  it('says the look-through was not applied when no holdings were found', () => {
    const lookThrough = ScorecardFixtures.lookThrough({
      status: 'unavailable',
      source: null,
      asOf: null,
      coveredWeightPct: 0,
      buyWeightPct: 0,
      buyWeightSharePct: null,
      holdings: [],
      note: 'Holdings for this fund could not be read from Yahoo or an issuer file.',
    });

    const view = ScorecardUtils.lookThrough(ScorecardFixtures.etf({lookThrough}));

    expect(view?.headline).toBe('No holdings found: the look-through was not applied.');
    expect(view?.sourceLine).toBeNull();
    expect(view?.degraded).toBe(true);
    expect(view?.holdings).toEqual([]);
  });

  it('labels a line without a symbol by its name, and one with neither as unlisted', () => {
    const base = ScorecardFixtures.lookThrough();
    const lookThrough = ScorecardFixtures.lookThrough({
      holdings: [
        {symbol: null, name: 'Cash', weightPct: 5.25, word: null, firedRuleId: null},
        {symbol: null, name: null, weightPct: 4, word: null, firedRuleId: null},
        ...base.holdings.slice(2),
      ],
    });

    const view = ScorecardUtils.lookThrough(ScorecardFixtures.etf({lookThrough}));

    expect(view?.holdings[0]).toMatchObject({label: 'Cash', name: null, weight: '5.3%'});
    expect(view?.holdings[1].label).toBe('Unlisted line');
  });
});

describe('ScorecardUtils.rules for an ETF', () => {
  // Both shares are LookThrough conditions, so only the subject tells the AVOID condition from the BUY one.
  it('labels each look-through condition by the share its subject names', () => {
    const verdict = ScorecardFixtures.withSubjects(ScorecardFixtures.etf().verdict, {
      etf_avoid: 'Share of the top-10 weight reading AVOID',
      etf_buy: 'Share of the top-10 weight reading BUY or better',
    });
    const rules = ScorecardUtils.rules(verdict);
    const condition = (id: string) => rules.find(r => r.id === id)?.conditions[0];

    expect(condition('etf_avoid')).toMatchObject({
      text: 'Share of the top-10 weight reading AVOID > 50%',
      actual: '10%',
    });
    expect(condition('etf_buy')).toMatchObject({
      text: 'Share of the top-10 weight reading BUY or better > 50%',
      actual: '60%',
    });
  });

  it('words a missing look-through as an explicit rule', () => {
    const rule = ScorecardUtils.rules(ScorecardFixtures.etf().verdict).find(
      r => r.id === 'etf_no_data'
    );

    expect(rule?.conditions[1].text).toBe('Look-through is missing');
  });
});
