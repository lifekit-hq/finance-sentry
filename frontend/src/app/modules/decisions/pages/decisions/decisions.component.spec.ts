import {TestBed} from '@angular/core/testing';
import {ActivatedRoute, convertToParamMap, provideRouter} from '@angular/router';
import {ERROR_MESSAGES} from '@lifekit-hq/core';
import {ASYNC_STATE_SHOW_DELAY_MS, CmnDrawerService} from '@lifekit-hq/ui';
import {EMPTY, NEVER, of, Subject} from 'rxjs';
import {beforeEach, describe, expect, it, onTestFinished, vi} from 'vitest';

import {ERROR_MESSAGES_REGISTRY} from '../../../../core/errors/error-messages.registry';
import {
  GAIN_TEXT_CLASS,
  LOSS_TEXT_CLASS,
} from '../../../../shared/constants/chart-colour/chart-colour.constants';
import {LEDGER_DECISION_QUERY_PARAM} from '../../../../shared/enums/app-route/app-route.enum';
import {
  type RecommendationDto,
  type RecommendationsResult,
} from '../../../../shared/models/recommendation/recommendation.model';
import {DECISIONS_EMPTY_COPY} from '../../constants/recommendation/recommendation.constants';
import {DecisionSheetService} from '../../services/decision-sheet.service';
import {RecommendationService} from '../../services/recommendation.service';
import {ScorecardService} from '../../services/scorecard.service';
import {ThesisService} from '../../services/thesis.service';
import {ThesisRevisionService} from '../../services/thesis-revision.service';
import {ThesisRevisionSheetService} from '../../services/thesis-revision-sheet.service';
import {DecisionsComponent} from './decisions.component';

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
describe('DecisionsComponent', () => {
  let list: ReturnType<typeof vi.fn>;
  let open: ReturnType<typeof vi.fn>;
  let read: ReturnType<typeof vi.fn>;
  let revisionList: ReturnType<typeof vi.fn>;
  let revisionOpen: ReturnType<typeof vi.fn>;
  let thesisList: ReturnType<typeof vi.fn>;

  let drawerOpen: ReturnType<typeof vi.fn>;

  const providers = (linkedId: string | null = null) => [
    provideRouter([]),
    {
      provide: ActivatedRoute,
      useValue: {
        snapshot: {
          queryParamMap: convertToParamMap(
            linkedId ? {[LEDGER_DECISION_QUERY_PARAM]: linkedId} : {}
          ),
        },
      },
    },
    {provide: RecommendationService, useValue: {list}},
    {provide: DecisionSheetService, useValue: {open}},
    {provide: ScorecardService, useValue: {read}},
    {provide: ThesisRevisionService, useValue: {list: revisionList}},
    {provide: ThesisRevisionSheetService, useValue: {open: revisionOpen}},
    {provide: ThesisService, useValue: {list: thesisList}},
    // Below 1280px the page opens a proposal in the drawer; the detail has its own spec.
    {provide: CmnDrawerService, useValue: {open: drawerOpen}},
    {provide: ERROR_MESSAGES, useValue: ERROR_MESSAGES_REGISTRY},
  ];

  const render = (result: RecommendationsResult, linkedId: string | null = null) => {
    list.mockReturnValue(of(result));
    TestBed.configureTestingModule({providers: providers(linkedId)});
    const fixture = TestBed.createComponent(DecisionsComponent);
    fixture.detectChanges();
    return {fixture, host: fixture.nativeElement as HTMLElement};
  };

  beforeEach(() => {
    TestBed.resetTestingModule();
    list = vi.fn().mockReturnValue(NEVER);
    open = vi.fn().mockReturnValue(of(undefined));
    read = vi.fn().mockReturnValue(EMPTY);
    revisionList = vi.fn().mockReturnValue(of({pending: [], decided: []}));
    revisionOpen = vi.fn().mockReturnValue(of(undefined));
    thesisList = vi.fn().mockReturnValue(of([]));
    drawerOpen = vi.fn(() => ({
      beforeClose$: new Subject<void>(),
      afterClosed: () => new Subject<void>(),
      close: vi.fn(),
    }));
  });

  it('says plainly that Finance Sentry never trades', () => {
    const {host} = render({pending: [], decided: []});

    expect(host.textContent).toContain('Finance Sentry never trades');
  });

  it("sends the owner to the venue each order names, since a coin's order goes to its crypto venue, not IBKR", () => {
    const {host} = render({pending: [], decided: []});
    const intro = host.querySelector('cmn-prose')?.textContent ?? '';

    expect(intro).toContain('place yourself at the venue it names');
    expect(intro).not.toContain('IBKR');
  });

  it('holds the place of the pending rows and the decided list while the queue loads', () => {
    vi.useFakeTimers();
    onTestFinished(() => {
      vi.useRealTimers();
    });
    TestBed.configureTestingModule({providers: providers()});
    const fixture = TestBed.createComponent(DecisionsComponent);
    fixture.detectChanges();
    vi.advanceTimersByTime(ASYNC_STATE_SHOW_DELAY_MS);
    fixture.detectChanges();
    const skeleton = (fixture.nativeElement as HTMLElement).querySelector(
      '[data-testid="decisions-skeleton"]'
    );

    expect(skeleton?.querySelector('cmn-skeleton[shape="row"]')).not.toBeNull();
    expect(skeleton?.textContent).not.toContain(DECISIONS_EMPTY_COPY.message);
  });

  it('stays silent with nothing proposed', () => {
    const {host} = render({pending: [], decided: []});

    expect(host.textContent).toContain(DECISIONS_EMPTY_COPY.message);
    expect(host.querySelector('[data-testid^="decision-row-"]')).toBeNull();
  });

  // FIS-153: the concept's row, a 36px mark, the ticker, one muted fact line and the value on the right.
  it('lists pending proposals oldest first as rows: mark, ticker, move and trigger, value', () => {
    const {host} = render({
      pending: [
        mkRecommendation({id: 'b', ticker: 'GRAB', createdAt: '2026-10-12T00:00:00Z'}),
        mkRecommendation({
          id: 'a',
          ticker: 'DRAM',
          action: 'Exit',
          sizeUsd: 6420,
          createdAt: '2026-10-01T00:00:00Z',
        }),
      ],
      decided: [],
    });

    const rows = Array.from(host.querySelectorAll('[data-testid^="decision-row-"]'));
    expect(rows.map(r => r.getAttribute('data-testid'))).toEqual([
      'decision-row-DRAM',
      'decision-row-GRAB',
    ]);
    expect(rows[0].querySelector('cmn-institution-avatar')?.getAttribute('size')).toBe('lg');
    expect(rows[0].querySelector('[data-testid="row-name"]')?.textContent).toBe('DRAM');
    const facts = Array.from(rows[0].querySelectorAll('[data-testid="row-facts"] span'));
    expect(facts.map(f => f.textContent)).toEqual(['Exit', 'Risk rule breached']);
    expect(rows[0].textContent).toContain('$6,420');
    expect(rows[0].textContent).not.toContain('Invalidated if');
    expect(host.querySelector('[data-testid="decisions-pending-count"]')?.textContent).toBe('2');
    expect(host.querySelector('fns-decision-detail')).toBeNull();
    expect(host.querySelector('[data-testid="decided-row"]')).toBeNull();
    expect(host.textContent).toContain('No decisions in the last 30 days.');
  });

  describe('detail', () => {
    const GRAB = mkRecommendation({id: 'rec-9'});
    const NVDA = mkRecommendation({
      id: 'rec-7',
      ticker: 'NVDA',
      status: 'Confirmed',
      execution: 'Executed',
      decidedAt: '2026-10-05T00:00:00Z',
    });

    // FIS-153: tapping a row never leaves the page; below 1280px the detail is a bottom sheet.
    it('opens a pressed row in the sheet, the whole row one button', () => {
      const {fixture, host} = render({pending: [GRAB], decided: [NVDA]});
      const row = host.querySelector('[data-testid="decision-row-GRAB"]');

      expect(row?.querySelectorAll('button')).toHaveLength(1);
      row?.querySelector<HTMLButtonElement>('button')?.click();
      fixture.detectChanges();

      expect(fixture.componentInstance.store.selected()?.id).toBe('rec-9');
      expect(drawerOpen).toHaveBeenCalledWith(
        expect.anything(),
        expect.objectContaining({title: 'Decision'})
      );
    });

    it('opens a decided row too, so what was recorded is one press away', () => {
      const {fixture, host} = render({pending: [GRAB], decided: [NVDA]});

      host.querySelector<HTMLButtonElement>('[data-testid="decided-row"] button')?.click();
      fixture.detectChanges();

      expect(fixture.componentInstance.store.selected()?.id).toBe('rec-7');
      expect(fixture.componentInstance.detailOpen()).toBe(true);
    });

    it('steps with the arrow keys from the last pending row into the decided ones', () => {
      const {fixture} = render({pending: [GRAB], decided: [NVDA]});
      const page = fixture.componentInstance;

      page.select(GRAB);
      page.step(1);
      expect(page.store.selected()?.id).toBe('rec-7');
      page.step(1);
      expect(page.store.selected()?.id).toBe('rec-7');
      page.step(-1);
      expect(page.store.selected()?.id).toBe('rec-9');
    });

    it('opens the proposal a link names once the queue has loaded', () => {
      const {fixture} = render({pending: [GRAB], decided: [NVDA]}, 'rec-7');

      expect(fixture.componentInstance.detailOpen()).toBe(true);
      expect(fixture.componentInstance.store.selected()?.id).toBe('rec-7');
    });

    it('stays on the queue when a link names no proposal in it', () => {
      const {fixture} = render({pending: [GRAB], decided: []}, 'gone');

      expect(fixture.componentInstance.detailOpen()).toBe(false);
    });
  });

  it("shows decided outcomes with the owner's decision valued against the S&P 500, toned by sign", () => {
    const {host} = render({
      pending: [],
      decided: [
        mkRecommendation({
          id: 'a',
          action: 'Add',
          status: 'Confirmed',
          execution: 'Executed',
          decidedAt: '2026-10-05T00:00:00Z',
          excessReturnPct: 3.2,
          decisionValuePct: 3.2,
        }),
        mkRecommendation({
          id: 'b',
          ticker: 'DRAM',
          action: 'Exit',
          status: 'Rejected',
          decisionNote: 'Still a core holding.',
          decidedAt: '2026-10-04T00:00:00Z',
          excessReturnPct: 1.5,
          decisionValuePct: 1.5,
        }),
        mkRecommendation({
          id: 'c',
          ticker: 'AAPL',
          action: 'Exit',
          status: 'Confirmed',
          execution: 'Executed',
          decidedAt: '2026-10-03T00:00:00Z',
          excessReturnPct: 2,
          decisionValuePct: -2,
        }),
        mkRecommendation({
          id: 'd',
          ticker: 'MSFT',
          action: 'Add',
          status: 'Rejected',
          decidedAt: '2026-10-02T00:00:00Z',
          excessReturnPct: 4,
          decisionValuePct: -4,
        }),
        mkRecommendation({
          id: 'e',
          ticker: 'AMZN',
          action: 'Trim',
          status: 'Confirmed',
          execution: 'Unexecuted',
          decidedAt: '2026-10-01T00:00:00Z',
          excessReturnPct: 6,
        }),
        mkRecommendation({
          id: 'f',
          ticker: 'KO',
          action: 'Hold',
          status: 'Rejected',
          decidedAt: '2026-09-30T00:00:00Z',
          excessReturnPct: 0.8,
        }),
        mkRecommendation({id: 'g', ticker: 'NVDA', status: 'Expired', excessReturnPct: 0}),
        mkRecommendation({id: 'h', ticker: 'META', status: 'Superseded'}),
      ],
    });

    expect(host.textContent).toContain('Nothing is waiting on you.');
    const rows = Array.from(host.querySelectorAll('[data-testid="decided-row"]'));
    expect(rows).toHaveLength(8);
    const facts = (row: Element) =>
      Array.from(row.querySelectorAll('[data-testid="row-facts"] span')).map(f => f.textContent);
    expect(facts(rows[0])).toEqual(['Add', 'Placed at the broker', '5 Oct']);
    expect(facts(rows[1])).toEqual(['Exit', 'Rejected', '4 Oct']);
    expect(facts(rows[4])).toEqual(['Trim', 'Not placed within a week', '1 Oct']);
    expect(facts(rows[6])).toEqual(['Trim', 'Expired without a decision', '19 Oct']);
    const figures = Array.from(host.querySelectorAll('[data-testid="decisions-excess-figure"]'));
    expect(figures.map(e => e.textContent?.trim())).toEqual([
      '+3.2 pts',
      '+1.5 pts',
      '-2.0 pts',
      '-4.0 pts',
      '+0.8 pts',
    ]);
    const bases = Array.from(host.querySelectorAll('[data-testid="decisions-excess"]'));
    expect(bases.map(e => e.lastElementChild?.textContent?.trim())).toEqual([
      'decision vs S&P 500',
      'decision vs S&P 500',
      'decision vs S&P 500',
      'decision vs S&P 500',
      'name vs S&P 500',
    ]);
    expect(figures[0].className).toContain(GAIN_TEXT_CLASS);
    expect(figures[1].className).toContain(GAIN_TEXT_CLASS);
    expect(figures[2].className).toContain(LOSS_TEXT_CLASS);
    expect(figures[3].className).toContain(LOSS_TEXT_CLASS);
    expect(figures[4].className).toContain('text-text-secondary');
    expect(rows[4].querySelector('[data-testid="decisions-excess"]')).toBeNull();
    expect(rows[6].querySelector('[data-testid="decisions-excess"]')).toBeNull();
    expect(rows[7].querySelector('[data-testid="decisions-excess"]')).toBeNull();
  });
});
