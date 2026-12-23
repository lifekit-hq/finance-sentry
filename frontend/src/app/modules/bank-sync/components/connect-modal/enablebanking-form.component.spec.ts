import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {beforeEach, describe, expect, it, vi} from 'vitest';

import {ConnectStore} from '../../store/connect/connect.store';
import {type ConnectStrategy} from '../../strategies/connect-strategy';
import {CONNECT_STRATEGY} from '../../strategies/connect-strategy.token';
import {EnableBankingFormComponent} from './enablebanking-form.component';

describe('EnableBankingFormComponent', () => {
  beforeEach(() => {
    TestBed.resetTestingModule();
  });

  function setup() {
    const strategy: ConnectStrategy = {
      slug: 'enablebanking',
      formComponent: class {},
      submit: vi.fn(),
    };
    const store = {
      errorMessage: signal(''),
      isConnectLoading: signal(false),
      connect: vi.fn(),
      setModalStep: vi.fn(),
    };
    TestBed.configureTestingModule({
      providers: [
        {provide: ConnectStore, useValue: store},
        {provide: CONNECT_STRATEGY, useValue: strategy},
      ],
    });
    const fixture = TestBed.createComponent(EnableBankingFormComponent);
    fixture.detectChanges();
    return {fixture, store, strategy};
  }

  it('starts the consent through the Enable Banking strategy', () => {
    const {fixture, store, strategy} = setup();

    fixture.componentInstance.connect();

    expect(store.connect).toHaveBeenCalledWith({strategy, payload: null});
  });

  it('goes back to the provider picker', () => {
    const {fixture, store} = setup();

    fixture.componentInstance.back();

    expect(store.setModalStep).toHaveBeenCalledWith('provider-picker');
  });
});
