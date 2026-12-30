import {describe, expect, it} from 'vitest';

import {type RecommendationDto} from '../../../shared/models/recommendation/recommendation.model';
import {RecommendationUtils} from './recommendation.utils';

function mkRecommendation(overrides: Partial<RecommendationDto> = {}): RecommendationDto {
  return {
    id: 'rec-1',
    ticker: 'GRAB',
    action: 'Trim',
    status: 'Pending',
    createdBy: 'Ledger',
    origin: 'Ledger',
    triggerKind: 'RiskRule',
    triggerRef: 'concentration',
    rationale: 'Above the single-name cap.',
    confidence: 'Medium',
    invalidationTrigger: 'Back under the cap.',
    evidence: [],
    sizeUsd: 2080,
    sizeShares: 660,
    isCoin: false,
    shareOfBookBeforePct: 12.2,
    shareOfBookAfterPct: 9.5,
    limitPrice: 3.13,
    limitCurrency: 'USD',
    venue: 'IBKR',
    orderText: 'SELL 660 GRAB / LIMIT 3.13 USD DAY / IBKR',
    createdAt: '2026-10-12T09:00:00Z',
    expiresAt: '2026-10-19T09:00:00Z',
    decidedAt: null,
    decisionNote: null,
    execution: 'Pending',
    executedAt: null,
    subjectReturnPct: null,
    benchmarkReturnPct: null,
    excessReturnPct: null,
    decisionValuePct: null,
    outcomeScoredAt: null,
    ...overrides,
  };
}

describe('RecommendationUtils.rowValue', () => {
  it('reads a move as its whole-dollar size', () => {
    expect(RecommendationUtils.rowValue(mkRecommendation({sizeUsd: 2080}))).toBe('$2,080');
  });

  it('reads a Hold as the share of book it keeps', () => {
    expect(
      RecommendationUtils.rowValue(mkRecommendation({action: 'Hold', shareOfBookBeforePct: 12.2}))
    ).toBe('12.2%');
  });

  it('is empty when the proposal carries no size', () => {
    expect(RecommendationUtils.rowValue(mkRecommendation({sizeUsd: null}))).toBe('');
  });
});

describe('RecommendationUtils.sizeLine', () => {
  it('reads a trim as shares, dollars and the share of book it moves', () => {
    expect(RecommendationUtils.sizeLine(mkRecommendation())).toBe(
      'Sell 660 shares (about $2,080), taking it from 12.2% to 9.5% of book'
    );
  });

  it('reads an add as a buy', () => {
    expect(
      RecommendationUtils.sizeLine(
        mkRecommendation({action: 'Add', shareOfBookBeforePct: 2, shareOfBookAfterPct: 4})
      )
    ).toBe('Buy 660 shares (about $2,080), taking it from 2.0% to 4.0% of book');
  });

  it('reads an exit as selling all of it', () => {
    expect(
      RecommendationUtils.sizeLine(mkRecommendation({action: 'Exit', shareOfBookAfterPct: 0}))
    ).toBe('Sell all 660 shares (about $2,080), taking it from 12.2% to 0.0% of book');
  });

  // Goal: a proposal on a coin reads its size in the coin's units, never shares, on the decision card and sheet.
  it('reads a coin in its own units', () => {
    expect(
      RecommendationUtils.sizeLine(
        mkRecommendation({
          ticker: 'XRP',
          action: 'Add',
          isCoin: true,
          sizeShares: 615.763546,
          sizeUsd: 500,
          shareOfBookBeforePct: 0,
          shareOfBookAfterPct: 1,
        })
      )
    ).toBe('Buy 615.7635 XRP (about $500), taking it from 0.0% to 1.0% of book');
  });

  it('reads a coin exit as selling all of its units', () => {
    expect(
      RecommendationUtils.sizeLine(
        mkRecommendation({
          ticker: 'ETH',
          action: 'Exit',
          isCoin: true,
          sizeShares: 2.5,
          sizeUsd: 3923.3,
          shareOfBookBeforePct: 5.2,
          shareOfBookAfterPct: 0,
        })
      )
    ).toBe('Sell all 2.5 ETH (about $3,923), taking it from 5.2% to 0.0% of book');
  });

  it('keeps fractional shares', () => {
    expect(
      RecommendationUtils.sizeLine(
        mkRecommendation({sizeShares: 0.125, sizeUsd: null, shareOfBookAfterPct: null})
      )
    ).toBe('Sell 0.125 shares');
  });

  it('falls back to dollars when shares are unknown', () => {
    expect(
      RecommendationUtils.sizeLine(mkRecommendation({sizeShares: null, shareOfBookBeforePct: null}))
    ).toBe('Sell about $2,080');
  });

  it('treats zero shares as unknown', () => {
    expect(
      RecommendationUtils.sizeLine(
        mkRecommendation({sizeShares: 0, sizeUsd: null, shareOfBookBeforePct: null})
      )
    ).toBe('Sell - size not set');
  });

  it('reads an exit with no size as the whole position', () => {
    expect(
      RecommendationUtils.sizeLine(
        mkRecommendation({action: 'Exit', sizeShares: null, sizeUsd: null})
      )
    ).toBe('Sell the whole position, taking it from 12.2% to 9.5% of book');
  });

  it('reads a hold as the position kept at its share of book', () => {
    expect(RecommendationUtils.sizeLine(mkRecommendation({action: 'Hold'}))).toBe(
      'Keep the position at 12.2% of book'
    );
  });

  it('reads a hold with no share as kept as it is', () => {
    expect(
      RecommendationUtils.sizeLine(mkRecommendation({action: 'Hold', shareOfBookBeforePct: null}))
    ).toBe('Keep the position as it is');
  });
});

describe('RecommendationUtils.shareClause', () => {
  it('names both shares of book', () => {
    expect(RecommendationUtils.shareClause(mkRecommendation())).toBe(
      'taking it from 12.2% to 9.5% of book'
    );
  });

  it('is empty when a share is unknown', () => {
    expect(RecommendationUtils.shareClause(mkRecommendation({shareOfBookAfterPct: null}))).toBe('');
  });
});

describe('RecommendationUtils.outcome', () => {
  it('says an expired proposal went undecided', () => {
    expect(RecommendationUtils.outcome(mkRecommendation({status: 'Expired'}))).toBe(
      'Expired without a decision'
    );
  });

  it('says a superseded proposal was replaced', () => {
    expect(RecommendationUtils.outcome(mkRecommendation({status: 'Superseded'}))).toBe(
      'Replaced by a newer proposal'
    );
  });

  it('carries the rejection reason', () => {
    expect(
      RecommendationUtils.outcome(
        mkRecommendation({status: 'Rejected', decisionNote: 'Still a core holding.'})
      )
    ).toBe('Rejected: Still a core holding.');
  });

  it('reads a rejection with no reason on file', () => {
    expect(RecommendationUtils.outcome(mkRecommendation({status: 'Rejected'}))).toBe('Rejected');
  });

  it('is empty while pending', () => {
    expect(RecommendationUtils.outcome(mkRecommendation())).toBe('');
  });

  it('says a confirmed proposal was placed once a matching fill landed', () => {
    expect(
      RecommendationUtils.outcome(mkRecommendation({status: 'Confirmed', execution: 'Executed'}))
    ).toBe('Placed at the broker');
  });

  it('says a confirmed proposal was not placed when the window closed', () => {
    expect(
      RecommendationUtils.outcome(mkRecommendation({status: 'Confirmed', execution: 'Unexecuted'}))
    ).toBe('Not placed within a week');
  });

  it('waits for a matching fill', () => {
    expect(RecommendationUtils.outcome(mkRecommendation({status: 'Confirmed'}))).toBe(
      'Waiting for a matching fill'
    );
  });

  it('needs no order for a confirmed hold', () => {
    expect(
      RecommendationUtils.outcome(
        mkRecommendation({status: 'Confirmed', action: 'Hold', execution: 'NotApplicable'})
      )
    ).toBe('No order needed');
  });
});

describe('RecommendationUtils.excessLine', () => {
  const scored = (overrides: Partial<RecommendationDto>) =>
    mkRecommendation({status: 'Confirmed', execution: 'Executed', ...overrides});

  it('is empty until scored', () => {
    expect(RecommendationUtils.excessLine(mkRecommendation())).toBe('');
  });

  it('reads a confirmed add as the name return over the S&P 500', () => {
    expect(
      RecommendationUtils.excessLine(
        scored({action: 'Add', excessReturnPct: 3.21, decisionValuePct: 3.21})
      )
    ).toBe('decision +3.2 pts vs S&P 500');
  });

  it('reads a confirmed hold as the name return over the S&P 500', () => {
    expect(
      RecommendationUtils.excessLine(
        scored({
          action: 'Hold',
          execution: 'NotApplicable',
          excessReturnPct: -1.5,
          decisionValuePct: -1.5,
        })
      )
    ).toBe('decision -1.5 pts vs S&P 500');
  });

  it('reads a confirmed exit as the S&P 500 over the name, so the name lagging is a plus', () => {
    expect(
      RecommendationUtils.excessLine(
        scored({action: 'Exit', excessReturnPct: -5.3, decisionValuePct: 5.3})
      )
    ).toBe('decision +5.3 pts vs S&P 500');
  });

  it('reads a confirmed trim whose name kept outperforming as a cost', () => {
    expect(
      RecommendationUtils.excessLine(
        scored({action: 'Trim', excessReturnPct: 2, decisionValuePct: -2})
      )
    ).toBe('decision -2.0 pts vs S&P 500');
  });

  it('reads a rejected exit as the name return over the S&P 500, since the name was kept', () => {
    expect(
      RecommendationUtils.excessLine(
        mkRecommendation({
          action: 'Exit',
          status: 'Rejected',
          excessReturnPct: 5.3,
          decisionValuePct: 5.3,
        })
      )
    ).toBe('decision +5.3 pts vs S&P 500');
  });

  it('reads a rejected add as the S&P 500 over the name, since the name was not bought', () => {
    expect(
      RecommendationUtils.excessLine(
        mkRecommendation({
          action: 'Add',
          status: 'Rejected',
          excessReturnPct: 4,
          decisionValuePct: -4,
        })
      )
    ).toBe('decision -4.0 pts vs S&P 500');
  });

  it('reads a rejected hold as the plain name figure, not a decision score', () => {
    expect(
      RecommendationUtils.excessLine(
        mkRecommendation({action: 'Hold', status: 'Rejected', excessReturnPct: 2.4})
      )
    ).toBe('name +2.4 pts vs S&P 500');
  });

  it('is empty for a confirmed order that was never placed', () => {
    expect(
      RecommendationUtils.excessLine(
        scored({action: 'Exit', execution: 'Unexecuted', excessReturnPct: -5.3})
      )
    ).toBe('');
  });

  it('is empty for a proposal that closed undecided', () => {
    expect(
      RecommendationUtils.excessLine(mkRecommendation({status: 'Expired', excessReturnPct: 1}))
    ).toBe('');
  });

  it('reads par without a sign', () => {
    expect(
      RecommendationUtils.excessLine(
        scored({action: 'Trim', excessReturnPct: 0, decisionValuePct: 0})
      )
    ).toBe('decision 0.0 pts vs S&P 500');
  });
});

// FIS-153: a decided row carries the figure in its amount column and what it measures under it.
describe('RecommendationUtils.excessFigure and excessBasis', () => {
  it("split a scored decision into its figure and the decision's basis", () => {
    const rec = mkRecommendation({
      status: 'Confirmed',
      execution: 'Executed',
      excessReturnPct: -5.3,
      decisionValuePct: 5.3,
    });

    expect(RecommendationUtils.excessFigure(rec)).toBe('+5.3 pts');
    expect(RecommendationUtils.excessBasis(rec)).toBe('decision vs S&P 500');
  });

  it("read a rejected hold's figure against the name itself", () => {
    const rec = mkRecommendation({action: 'Hold', status: 'Rejected', excessReturnPct: 2.4});

    expect(RecommendationUtils.excessFigure(rec)).toBe('+2.4 pts');
    expect(RecommendationUtils.excessBasis(rec)).toBe('name vs S&P 500');
  });

  it('are both empty until scored', () => {
    const rec = mkRecommendation({status: 'Expired', excessReturnPct: 1});

    expect(RecommendationUtils.excessFigure(rec)).toBe('');
    expect(RecommendationUtils.excessBasis(rec)).toBe('');
  });
});

// FIS-153: the row's one muted fact line.
describe('RecommendationUtils.rowFacts', () => {
  it('names a pending move and what raised it', () => {
    expect(
      RecommendationUtils.rowFacts(mkRecommendation({action: 'Exit', triggerKind: 'ThesisBreak'}))
    ).toEqual(['Exit', 'Thesis break']);
  });

  it('names a decided move and what became of it, leaving the reason and the day to the detail', () => {
    expect(
      RecommendationUtils.rowFacts(
        mkRecommendation({
          action: 'Add',
          status: 'Rejected',
          decisionNote: 'Still a core holding.',
          decidedAt: '2026-10-04T10:00:00Z',
        })
      )
    ).toEqual(['Add', 'Rejected']);
  });

  it('says what became of a decided proposal in a word or two', () => {
    const outcome = (overrides: Partial<RecommendationDto>) =>
      RecommendationUtils.rowFacts(mkRecommendation(overrides))[1];
    expect(outcome({status: 'Confirmed', execution: 'Executed'})).toBe('Placed');
    expect(outcome({status: 'Confirmed', execution: 'Unexecuted'})).toBe('Not placed');
    expect(outcome({status: 'Confirmed', execution: 'Pending'})).toBe('Awaiting fill');
    expect(outcome({status: 'Confirmed', execution: 'NotApplicable'})).toBe('No order needed');
    expect(outcome({status: 'Expired'})).toBe('Expired');
    expect(outcome({status: 'Superseded'})).toBe('Replaced');
  });
});

describe('RecommendationUtils.excessTone', () => {
  const scored = (overrides: Partial<RecommendationDto>) =>
    mkRecommendation({status: 'Confirmed', execution: 'Executed', ...overrides});

  it('has no tone until scored', () => {
    expect(RecommendationUtils.excessTone(mkRecommendation())).toBeNull();
  });

  it('has no tone at par', () => {
    expect(
      RecommendationUtils.excessTone(scored({excessReturnPct: 0, decisionValuePct: 0}))
    ).toBeNull();
  });

  it('is a gain when a confirmed add picked a name that beat the S&P 500', () => {
    expect(
      RecommendationUtils.excessTone(
        scored({action: 'Add', excessReturnPct: 2, decisionValuePct: 2})
      )
    ).toBe('gain');
  });

  it('is a loss when a confirmed add picked a name that lagged', () => {
    expect(
      RecommendationUtils.excessTone(
        scored({action: 'Add', excessReturnPct: -2, decisionValuePct: -2})
      )
    ).toBe('loss');
  });

  it('is a gain when a confirmed exit sold a name that then lagged', () => {
    expect(
      RecommendationUtils.excessTone(
        scored({action: 'Exit', excessReturnPct: -2, decisionValuePct: 2})
      )
    ).toBe('gain');
  });

  it('is a loss when a confirmed trim sold a name that kept beating the S&P 500', () => {
    expect(
      RecommendationUtils.excessTone(
        scored({action: 'Trim', excessReturnPct: 2, decisionValuePct: -2})
      )
    ).toBe('loss');
  });

  it('is a gain when a rejected exit kept a name that beat the S&P 500', () => {
    expect(
      RecommendationUtils.excessTone(
        mkRecommendation({
          action: 'Exit',
          status: 'Rejected',
          excessReturnPct: 2,
          decisionValuePct: 2,
        })
      )
    ).toBe('gain');
  });

  it('is a loss when a rejected add passed on a name that beat the S&P 500', () => {
    expect(
      RecommendationUtils.excessTone(
        mkRecommendation({
          action: 'Add',
          status: 'Rejected',
          excessReturnPct: 2,
          decisionValuePct: -2,
        })
      )
    ).toBe('loss');
  });

  it('has no tone for a rejected hold', () => {
    expect(
      RecommendationUtils.excessTone(
        mkRecommendation({action: 'Hold', status: 'Rejected', excessReturnPct: 2})
      )
    ).toBeNull();
  });

  it('has no tone for a confirmed order that was never placed', () => {
    expect(
      RecommendationUtils.excessTone(
        scored({action: 'Exit', execution: 'Unexecuted', excessReturnPct: -2})
      )
    ).toBeNull();
  });
});

// Goal: a buy-back of a coin the owner sold names the crypto venue that recorded it, not IBKR.
describe('RecommendationUtils.venue', () => {
  it('is the venue the proposal names', () => {
    expect(RecommendationUtils.venue(mkRecommendation({venue: 'Revolut X'}))).toBe('Revolut X');
  });

  it('reads your broker when the proposal names none', () => {
    expect(RecommendationUtils.venue(mkRecommendation({venue: null}))).toBe('your broker');
  });
});

describe('RecommendationUtils.noTradeWall', () => {
  it('tells the owner to open the venue the order goes to', () => {
    expect(RecommendationUtils.noTradeWall(mkRecommendation({venue: 'Revolut X'}))).toBe(
      'Open Revolut X and place it yourself. Confirming only records your decision.'
    );
  });
});

describe('RecommendationUtils.orderLines', () => {
  it('splits the order text into its lines', () => {
    expect(RecommendationUtils.orderLines('SELL 660 GRAB / LIMIT 3.13 USD DAY / IBKR')).toEqual([
      'SELL 660 GRAB',
      'LIMIT 3.13 USD DAY',
      'IBKR',
    ]);
  });

  it('drops blank parts', () => {
    expect(RecommendationUtils.orderLines('SELL 1 GRAB /  / IBKR')).toEqual([
      'SELL 1 GRAB',
      'IBKR',
    ]);
  });

  it('is empty with no order text', () => {
    expect(RecommendationUtils.orderLines(null)).toEqual([]);
    expect(RecommendationUtils.orderLines('')).toEqual([]);
  });
});

describe('RecommendationUtils.oldestFirst', () => {
  it('orders by creation, oldest first, without touching the input', () => {
    const newer = mkRecommendation({id: 'b', createdAt: '2026-10-13T09:00:00Z'});
    const older = mkRecommendation({id: 'a', createdAt: '2026-10-01T09:00:00Z'});
    const input = [newer, older];

    expect(RecommendationUtils.oldestFirst(input).map(r => r.id)).toEqual(['a', 'b']);
    expect(input.map(r => r.id)).toEqual(['b', 'a']);
  });
});
