import {TestBed} from '@angular/core/testing';
import {CmnDialogService} from '@lifekit-hq/ui';
import {of} from 'rxjs';

import {ConnectStore} from '../../store/connect/connect.store';
import {setup, setupFixture} from './accounts-list.component.fixtures';

// An expired IBKR Flex token: the alert links to ?reconnect=ibkr-flex, which once matched no target and opened nothing,
// and the Flex problem used to mark the whole IBKR row as needing a reconnect.
describe('AccountsListComponent IBKR Flex side feed', () => {
  it('reconnect() on the Flex feed opens the IBKR form, where the Flex token is entered', () => {
    const connectStore = {openModal: vi.fn(), selectPickedProvider: vi.fn()};
    const dialog = {open: vi.fn().mockReturnValue({afterClosed: () => of(true)})};
    const fixture = setupFixture({provider: 'ibkr', syncStatus: 'synced'}, [
      {provide: ConnectStore, useValue: connectStore},
      {provide: CmnDialogService, useValue: dialog},
    ]);
    expect(TestBed.inject(ConnectStore)).toBe(connectStore);

    fixture.componentInstance.reconnect({provider: 'ibkr-flex'});

    expect(connectStore.selectPickedProvider).toHaveBeenCalledWith('ibkr');
    expect(dialog.open).toHaveBeenCalledWith(
      expect.anything(),
      expect.objectContaining({title: 'Update IBKR Flex token'})
    );
  });

  it('names a side feed that needs a new token on its own line, beside a synced institution', () => {
    const element = setup({
      provider: 'ibkr',
      category: 'brokerage',
      syncStatus: 'synced',
      sideFeeds: [
        {
          provider: 'ibkr-flex',
          name: 'IBKR Flex statement (trades and dividends)',
          syncStatus: 'reconnect_needed',
        },
      ],
    });

    const line = element.querySelector('[data-testid="side-feed-line"]');
    expect(line?.textContent).toContain('IBKR Flex statement (trades and dividends)');
    expect(line?.textContent).toContain('needs a new token');
    expect(line?.querySelector('cmn-button')?.textContent).toContain('Update token');
    expect(element.querySelector('[data-testid="attention-row"]')).toBeNull();
  });
});
