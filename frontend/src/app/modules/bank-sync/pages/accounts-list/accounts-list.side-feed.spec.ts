import {TestBed} from '@angular/core/testing';
import {CmnDialogService} from '@lifekit-hq/ui';
import {of} from 'rxjs';

import {ConnectStore} from '../../store/connect/connect.store';
import {setupFixture} from './accounts-list.component.fixtures';

// An expired IBKR Flex token: the alert links to ?reconnect=ibkr-flex, which once matched no target and opened nothing.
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
});
