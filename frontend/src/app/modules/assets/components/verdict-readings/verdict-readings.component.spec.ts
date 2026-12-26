import {TestBed} from '@angular/core/testing';
import {beforeEach, describe, expect, it} from 'vitest';

import {ScorecardFixtures} from '../../../../shared/models/scorecard/scorecard.fixtures';
import {type ScorecardDto} from '../../../../shared/models/scorecard/scorecard.model';
import {VerdictReadingsComponent} from './verdict-readings.component';

describe('VerdictReadingsComponent', () => {
  const render = (scorecard: ScorecardDto): HTMLElement => {
    const fixture = TestBed.createComponent(VerdictReadingsComponent);
    fixture.componentRef.setInput('scorecard', scorecard);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  const text = (host: HTMLElement, testId: string): string =>
    host.querySelector(`[data-testid="${testId}"]`)?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

  beforeEach(() => TestBed.resetTestingModule());

  it('shows Business, the price tag and the timing note side by side, each with its value', () => {
    const host = render(ScorecardFixtures.scorecard());

    expect(text(host, 'verdict-reading-business')).toContain('85 / 100');
    expect(text(host, 'verdict-reading-priceTag')).toContain('Rich');
    expect(text(host, 'verdict-reading-priceTag')).toContain(
      "The price against the business's fair value."
    );
    expect(text(host, 'verdict-reading-priceTag')).not.toContain('140 to 170');
    expect(text(host, 'verdict-reading-timing')).toContain('Stretched');
  });

  it('says on the timing note that it decides no word', () => {
    const host = render(ScorecardFixtures.scorecard());

    expect(text(host, 'verdict-reading-timing')).toContain('A timing note decides no word.');
  });

  it('shows a fund with its timing note only', () => {
    const host = render(ScorecardFixtures.etf());

    expect(host.querySelector('[data-testid="verdict-reading-business"]')).toBeNull();
    expect(host.querySelector('[data-testid="verdict-reading-priceTag"]')).toBeNull();
    expect(host.querySelector('[data-testid="verdict-reading-timing"]')).not.toBeNull();
  });

  it('shows nothing when the API sent no reading', () => {
    const host = render(
      ScorecardFixtures.scorecard({business: null, priceTag: null, timing: null})
    );

    expect(host.querySelector('[data-testid="verdict-readings"]')).toBeNull();
  });

  it('marks an unread Business as not read, with the reason', () => {
    const host = render(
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

    expect(text(host, 'verdict-reading-business')).toContain('Not read');
    expect(text(host, 'verdict-reading-business')).toContain('only two checks could be read');
    expect(
      host.querySelector('[data-testid="verdict-reading-business"]')?.getAttribute('data-tone')
    ).toBe('unread');
  });
});
