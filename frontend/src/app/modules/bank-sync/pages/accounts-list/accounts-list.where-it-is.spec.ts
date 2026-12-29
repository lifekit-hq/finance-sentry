import {type NetWorthBreakdownRow} from '../../../../shared/models/wealth/wealth.model';
import {setupFixture} from './accounts-list.component.fixtures';

describe('AccountsListComponent where the net worth is', () => {
  const row = (label: string, value: number, percent: number | null): NetWorthBreakdownRow => ({
    label,
    color: '#000',
    value,
    institutionCount: 1,
    percent,
  });

  // The asset-class split moved from Home to the top of Accounts.
  it('draws the held categories as shares of the bar, named with their amounts', () => {
    const fixture = setupFixture({}, [], {
      hasData: true,
      totalNetWorth: 10000,
      breakdown: [row('Brokerage', 8000, 80), row('Banking', 2000, 20)],
    });
    const el = fixture.nativeElement as HTMLElement;
    const legend = [...el.querySelectorAll('cmn-allocation-bar li')].map(item =>
      (item.textContent ?? '').replace(/\s+/g, ' ').trim()
    );

    expect(el.querySelector('[data-testid="allocation-bar"]')?.getAttribute('aria-label')).toBe(
      'Where your net worth is: Brokerage 80%, Banking 20%'
    );
    expect(legend).toEqual(['Brokerage80%$8,000.00', 'Banking20%$2,000.00']);
  });

  it('draws no bar for a single category', () => {
    const fixture = setupFixture({}, [], {
      hasData: true,
      totalNetWorth: 8000,
      breakdown: [row('Brokerage', 8000, 100)],
    });

    expect((fixture.nativeElement as HTMLElement).querySelector('cmn-allocation-bar')).toBeNull();
  });

  it('names a category below zero under the bar and leaves it out of the shares', () => {
    const fixture = setupFixture({}, [], {
      hasData: true,
      totalNetWorth: 9185.73,
      breakdown: [
        row('Brokerage', 9278.96, 50),
        row('Cash', 4000, 50),
        row('Banking', -93.23, null),
      ],
    });
    const el = fixture.nativeElement as HTMLElement;
    const below = el.querySelector('[data-testid="accounts-below-zero"]');

    expect([...(below?.children ?? [])].map(cell => cell.textContent?.trim())).toEqual([
      'Banking is below zero',
      '-$93.23',
    ]);
    expect(fixture.componentInstance.allocationSegments().map(s => s.label)).toEqual([
      'Brokerage',
      'Cash',
    ]);
  });
});
