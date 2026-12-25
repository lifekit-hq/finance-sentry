import {DOCUMENT} from '@angular/common';
import {TestBed} from '@angular/core/testing';
import {of} from 'rxjs';
import {beforeEach, describe, expect, it, vi} from 'vitest';

import {BankSyncService} from '../services/bank-sync.service';
import {EnableBankingConnectStrategy} from './enablebanking.strategy';

describe('EnableBankingConnectStrategy', () => {
  let strategy: EnableBankingConnectStrategy;
  let bankSync: {beginEnableBankingConnect: ReturnType<typeof vi.fn>};
  let assign: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    assign = vi.fn();
    bankSync = {
      beginEnableBankingConnect: vi
        .fn()
        .mockReturnValue(
          of({link: 'https://tilisy.enablebanking.com/ais/start?sessionid=s', reference: 'ref'})
        ),
    };
    TestBed.configureTestingModule({
      providers: [
        {provide: BankSyncService, useValue: bankSync},
        {provide: DOCUMENT, useValue: {location: {assign}}},
        EnableBankingConnectStrategy,
      ],
    });
    strategy = TestBed.inject(EnableBankingConnectStrategy);
  });

  it('sends the browser to the consent link the backend returned', () => {
    strategy.submit().subscribe();

    expect(assign).toHaveBeenCalledWith('https://tilisy.enablebanking.com/ais/start?sessionid=s');
  });

  it('reports a bank/POLLING outcome while the browser leaves for the bank', () => {
    let outcome: unknown;
    strategy.submit().subscribe(o => (outcome = o));

    expect(outcome).toEqual({successCode: 'POLLING', count: 0, institutionType: 'bank'});
  });

  it('exposes slug "enablebanking"', () => {
    expect(strategy.slug).toBe('enablebanking');
  });
});
