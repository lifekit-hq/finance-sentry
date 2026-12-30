import {TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';
import {beforeEach, describe, expect, it, vi} from 'vitest';

import {type RecommendationDto} from '../../../../shared/models/recommendation/recommendation.model';
import {ScorecardFixtures} from '../../../../shared/models/scorecard/scorecard.fixtures';
import {DecisionDetailComponent} from './decision-detail.component';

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

// FIS-153: the Decisions queue opens a proposal in its own pane or sheet instead of a page of its own.
describe('DecisionDetailComponent', () => {
  const render = (recommendation: RecommendationDto, scorecard = ScorecardFixtures.scorecard()) => {
    const fixture = TestBed.createComponent(DecisionDetailComponent);
    fixture.componentRef.setInput('recommendation', recommendation);
    fixture.componentRef.setInput('scorecard', scorecard);
    fixture.detectChanges();
    return {fixture, host: fixture.nativeElement as HTMLElement};
  };

  beforeEach(() => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({providers: [provideRouter([])]});
  });

  it('shows the whole record without a box of its own, the pane or sheet being the surface', () => {
    const {host} = render(mkRecommendation());

    const record = host.querySelector('[data-testid="recommendation-card-GRAB"]');
    expect(record?.textContent).toContain('Invalidated if');
    expect(host.querySelector('cmn-card')).toBeNull();
    expect(host.querySelector('[data-testid="recommendation-verdict"]')).not.toBeNull();
  });

  it('links the ticker to its dossier', () => {
    const {host} = render(mkRecommendation());

    expect(host.querySelector('a')?.getAttribute('href')).toBe('/assets/GRAB');
  });

  it('holds Reject and Confirm under the record and sends the verdict pressed', () => {
    const {fixture, host} = render(mkRecommendation());
    const decide = vi.fn();
    fixture.componentInstance.decide.subscribe(decide);

    const actions = host.querySelector('[data-testid="decision-actions"]');
    expect(actions?.className).toContain('sticky');
    actions?.querySelector<HTMLElement>('[data-testid="recommendation-reject"] button')?.click();
    actions?.querySelector<HTMLElement>('[data-testid="recommendation-confirm"] button')?.click();

    expect(decide.mock.calls).toEqual([['reject'], ['confirm']]);
    expect(host.querySelector('[data-testid="recommendation-card-GRAB"] footer')).toBeNull();
  });

  it('swaps the actions for what was recorded once the proposal is decided', () => {
    const {host} = render(
      mkRecommendation({
        status: 'Confirmed',
        execution: 'Executed',
        decidedAt: '2026-10-13T00:00:00Z',
        decisionValuePct: 3.2,
        excessReturnPct: 3.2,
      })
    );

    expect(host.querySelector('[data-testid="decision-actions"]')).toBeNull();
    const recorded = host.querySelector('[data-testid="decision-recorded"]');
    expect(recorded?.textContent).toContain('Confirmed');
    expect(recorded?.textContent).toContain('Placed at the broker');
    expect(recorded?.textContent).toContain('decision +3.2 pts vs S&P 500');
  });
});
