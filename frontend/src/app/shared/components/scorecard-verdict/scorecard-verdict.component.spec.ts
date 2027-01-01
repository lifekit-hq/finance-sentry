import {TestBed} from '@angular/core/testing';
import {beforeEach, describe, expect, it} from 'vitest';

import {NOT_ADVICE_NOTICE} from '../../constants/legal/legal.constants';
import {VERDICT_STRUCTURE_BASIS_NOTE} from '../../constants/scorecard/scorecard.constants';
import {ScorecardFixtures} from '../../models/scorecard/scorecard.fixtures';
import {type ScorecardDto} from '../../models/scorecard/scorecard.model';
import {ScorecardVerdictComponent} from './scorecard-verdict.component';

describe('ScorecardVerdictComponent', () => {
  const render = (scorecard: ScorecardDto): HTMLElement => {
    const fixture = TestBed.createComponent(ScorecardVerdictComponent);
    fixture.componentRef.setInput('scorecard', scorecard);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  const text = (host: HTMLElement, testId: string): string =>
    host.querySelector(`[data-testid="${testId}"]`)?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

  beforeEach(() => TestBed.resetTestingModule());

  it('reads the verdict word, the rules version and the rule that fired', () => {
    const host = render(ScorecardFixtures.scorecard());

    expect(text(host, 'verdict-word')).toBe('WAIT');
    expect(host.textContent).toContain('Rules v3');
    expect(text(host, 'verdict-fired-rule')).toBe('Rule rich.');
  });

  it('shows the trend-only note when the API sends one, and nothing when it does not', () => {
    const card = ScorecardFixtures.scorecard();
    const note = 'A note the API sent with the word.';

    expect(text(render(card), 'verdict-trend-only-note')).toBe('');
    expect(
      text(render({...card, verdict: {...card.verdict, note}}), 'verdict-trend-only-note')
    ).toBe(note);
  });

  it('drops the word row, the notice and the fired rule when the summary is turned off, keeping the drill-down', () => {
    const fixture = TestBed.createComponent(ScorecardVerdictComponent);
    fixture.componentRef.setInput('scorecard', ScorecardFixtures.scorecard());
    fixture.componentRef.setInput('showSummary', false);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;

    expect(host.querySelector('[data-testid="verdict-word"]')).toBeNull();
    expect(host.querySelector('[data-testid="verdict-not-advice"]')).toBeNull();
    expect(host.querySelector('[data-testid="verdict-fired-rule"]')).toBeNull();
    expect(host.querySelector('[data-testid="verdict-why"]')).not.toBeNull();
  });

  it('drops the rule table, and keeps the axes, when the rules are turned off', () => {
    const fixture = TestBed.createComponent(ScorecardVerdictComponent);
    fixture.componentRef.setInput('scorecard', ScorecardFixtures.scorecard());
    fixture.componentRef.setInput('showRules', false);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;

    expect(host.querySelector('[data-testid="verdict-rule-buy"]')).toBeNull();
    expect(host.querySelector('[data-testid="verdict-structure-basis"]')).toBeNull();
    expect(host.querySelector('[data-testid="verdict-axis-Valuation"]')).not.toBeNull();
  });

  it('says beside the word that it is information, not advice', () => {
    const host = render(ScorecardFixtures.scorecard());

    expect(text(host, 'verdict-not-advice')).toBe(NOT_ADVICE_NOTICE);
  });

  it('keeps the drill-down closed until the owner opens it', () => {
    const host = render(ScorecardFixtures.scorecard());
    const why = host.querySelector<HTMLDetailsElement>('[data-testid="verdict-why"]');

    expect(why?.open).toBe(false);
    expect(why?.querySelector('summary')?.textContent).toContain('Why this verdict');
  });

  it('opens into the readings and the facts behind them, each with its headline', () => {
    const host = render(ScorecardFixtures.scorecard());

    for (const axis of [
      'Business',
      'PriceTag',
      'Timing',
      'Structure',
      'Fundamentals',
      'Crowding',
      'Valuation',
    ]) {
      expect(host.querySelector(`[data-testid="verdict-axis-${axis}"]`)).not.toBeNull();
    }
    expect(text(host, 'verdict-axis-Business')).toContain('85 / 100');
    expect(text(host, 'verdict-axis-PriceTag')).toContain('Rich');
    expect(text(host, 'verdict-axis-Timing')).toContain('A timing note decides no word.');
    expect(text(host, 'verdict-axis-Structure')).toContain('88 / 100 (raw 92)');
    const facts = Array.from(
      host.querySelectorAll('[data-testid="verdict-axis-Structure"] dt'),
      dt => `${dt.textContent?.trim()}: ${dt.nextElementSibling?.textContent?.trim()}`
    );
    expect(facts).toContain('Extension from 50-day MA: +24.0%');
    expect(text(host, 'verdict-axis-Valuation')).toContain('P/E +29.2% vs its own average');
    expect(text(host, 'verdict-axis-Crowding')).toContain('Extended at or above');
  });

  it('says so when an axis has no facts at all', () => {
    const card = ScorecardFixtures.scorecard();
    const host = render({...card, valuation: {...card.valuation, notApplicable: true}});

    expect(text(host, 'verdict-axis-Valuation')).toContain('No facts on this axis.');
  });

  it('lists the whole rule table and marks only the first match as fired', () => {
    const host = render(ScorecardFixtures.scorecard());
    const rules = Array.from(host.querySelectorAll('[data-testid^="verdict-rule-"]'));

    expect(rules.map(r => r.getAttribute('data-testid'))).toEqual([
      'verdict-rule-outside_universe',
      'verdict-rule-no_axis_data',
      'verdict-rule-weak_business',
      'verdict-rule-business_unread',
      'verdict-rule-business_middling',
      'verdict-rule-price_unread',
      'verdict-rule-rich',
      'verdict-rule-strong_buy',
      'verdict-rule-buy',
      'verdict-rule-otherwise',
    ]);
    expect(
      rules
        .filter(r => r.getAttribute('data-fired') === 'true')
        .map(r => r.getAttribute('data-testid'))
    ).toEqual(['verdict-rule-rich']);
    expect(text(host, 'verdict-rule-rich')).toContain('Fired');
    expect(text(host, 'verdict-rule-otherwise')).toContain('Also matched');
    expect(text(host, 'verdict-rule-weak_business')).not.toContain('matched');
  });

  it('shows the verdict word once as the badge, tagging only the rules that did not fire', () => {
    const host = render(ScorecardFixtures.scorecard());

    const tag = (ruleId: string): Element | null =>
      host.querySelector(`[data-testid="verdict-rule-${ruleId}"] cmn-tag`);

    expect(tag('rich')).toBeNull();
    expect(tag('weak_business')?.textContent?.trim()).toBe('AVOID');
    expect(tag('buy')).not.toBeNull();
  });

  it('shows each condition with its threshold, the value it read and whether it was met', () => {
    const host = render(ScorecardFixtures.scorecard());

    expect(text(host, 'verdict-rule-rich')).toContain('Price tag is Rich · read Rich: met');
    expect(text(host, 'verdict-rule-weak_business')).toContain('Business < 30 · read 85: not met');
  });

  it('names which trend score the timing note reads', () => {
    const card = ScorecardFixtures.scorecard();

    expect(text(render(card), 'verdict-structure-basis')).toBe(
      VERDICT_STRUCTURE_BASIS_NOTE.adjusted
    );
    TestBed.resetTestingModule();
    expect(
      text(
        render({...card, verdict: {...card.verdict, structureBasis: 'raw'}}),
        'verdict-structure-basis'
      )
    ).toBe(VERDICT_STRUCTURE_BASIS_NOTE.raw);
  });

  it('shows no fired-rule line when the table names no such rule', () => {
    const card = ScorecardFixtures.scorecard();
    const host = render({...card, verdict: {...card.verdict, firedRuleId: 'gone'}});

    expect(host.querySelector('[data-testid="verdict-fired-rule"]')).toBeNull();
  });

  it('carries no composite number anywhere', () => {
    const host = render(ScorecardFixtures.scorecard());

    expect(host.textContent?.toLowerCase()).not.toMatch(/composite|overall score|total score/);
  });

  it('shows the look-through basis of an ETF verdict above the drill-down', () => {
    const card = ScorecardFixtures.etf();
    const host = render({
      ...card,
      verdict: ScorecardFixtures.withSubjects(card.verdict, {
        etf_buy: 'Share of the top-10 weight reading BUY or better',
      }),
    });

    expect(text(host, 'verdict-word')).toBe('BUY');
    expect(host.querySelector('[data-testid="look-through"]')).not.toBeNull();
    expect(host.querySelectorAll('[data-testid="look-through-holding"]')).toHaveLength(10);
    expect(text(host, 'verdict-rule-etf_buy')).toContain(
      'Share of the top-10 weight reading BUY or better > 50%'
    );
  });

  it('shows no look-through for a name that is not an ETF', () => {
    const host = render(ScorecardFixtures.scorecard());

    expect(host.querySelector('[data-testid="look-through"]')).toBeNull();
  });
});
