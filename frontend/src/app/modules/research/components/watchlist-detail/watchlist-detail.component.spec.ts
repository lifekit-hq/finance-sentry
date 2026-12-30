import {TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';

import {type WatchlistRow} from '../../models/watchlist/watchlist.model';
import {WatchlistDetailComponent} from './watchlist-detail.component';

const PLTR: WatchlistRow = {
  id: 'w1',
  ticker: 'PLTR',
  exchange: 'NASDAQ',
  note: 'Add on a pullback to the 50-day average\nif US commercial revenue growth holds above 30%.',
  addedAt: '2026-09-02T10:00:00Z',
  dossierRoute: '/assets/PLTR',
};

function render(removable = true) {
  TestBed.configureTestingModule({providers: [provideRouter([])]});
  const fixture = TestBed.createComponent(WatchlistDetailComponent);
  fixture.componentRef.setInput('row', PLTR);
  fixture.componentRef.setInput('facts', ['NASDAQ', 'Added 2 Sept 2026']);
  fixture.componentRef.setInput('removable', removable);
  fixture.detectChanges();
  return {fixture, host: fixture.nativeElement as HTMLElement};
}

// FIS-153 (the FIS-116 concept): a watched name opens in a pane or sheet; its note, the way to its
// dossier and Remove live there instead of on the row.
describe('WatchlistDetailComponent', () => {
  it('shows the full note and links the ticker to its dossier', () => {
    const {host} = render();

    expect(host.querySelector('[data-testid="watchlist-row-note"]')?.textContent?.trim()).toBe(
      PLTR.note
    );
    const link = host.querySelector('a[data-testid="watchlist-ticker-link"]');
    expect(link?.getAttribute('href')).toBe('/assets/PLTR');
    expect(link?.textContent?.trim()).toBe('Open PLTR');
  });

  it('asks the page to remove the name', () => {
    const {fixture, host} = render();
    let removed = 0;
    fixture.componentInstance.remove.subscribe(() => removed++);

    host.querySelector<HTMLElement>('[data-testid="watchlist-remove"] button')?.click();

    expect(removed).toBe(1);
  });

  it('keeps Remove disabled while the name is still being added', () => {
    const {host} = render(false);

    expect(
      host.querySelector<HTMLButtonElement>('[data-testid="watchlist-remove"] button')?.disabled
    ).toBe(true);
  });
});
