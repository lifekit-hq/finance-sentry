import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {beforeEach, describe, expect, it} from 'vitest';

import {type ModalStep} from '../../models/connect/connect.model';
import {ConnectStore} from '../../store/connect/connect.store';
import {type ConnectStrategy} from '../../strategies/connect-strategy';
import {CONNECT_STRATEGIES, ConnectStrategyRegistry} from '../../strategies/connect-strategy.token';
import {ConnectModalComponent} from './connect-modal.component';

class MonobankFormStub {}
class BinanceFormStub {}
class RevolutXFormStub {}
class IbkrFormStub {}
class InzhurFormStub {}
class EnableBankingFormStub {}

const STRATEGIES: readonly ConnectStrategy[] = [
  {
    slug: 'monobank',
    formComponent: MonobankFormStub,
    submit: () => null as never,
  },
  {slug: 'binance', formComponent: BinanceFormStub, submit: () => null as never},
  {
    slug: 'revolut_x',
    formComponent: RevolutXFormStub,
    submit: () => null as never,
  },
  {slug: 'ibkr', formComponent: IbkrFormStub, submit: () => null as never},
  {slug: 'inzhur', formComponent: InzhurFormStub, submit: () => null as never},
  {slug: 'enablebanking', formComponent: EnableBankingFormStub, submit: () => null as never},
];

function buildStore(modalStep: ModalStep) {
  return {modalStep: signal<ModalStep>(modalStep)};
}

function configure(store: ReturnType<typeof buildStore>): void {
  TestBed.configureTestingModule({
    providers: [
      {provide: ConnectStore, useValue: store},
      {provide: CONNECT_STRATEGIES, useValue: STRATEGIES},
      ConnectStrategyRegistry,
    ],
  });
}

describe('ConnectModalComponent', () => {
  beforeEach(() => {
    TestBed.resetTestingModule();
  });

  it.each([
    ['monobank-form', MonobankFormStub],
    ['binance-form', BinanceFormStub],
    ['revolut-x-form', RevolutXFormStub],
    ['ibkr-form', IbkrFormStub],
    ['inzhur-form', InzhurFormStub],
    ['enablebanking-form', EnableBankingFormStub],
  ] as const)('resolves the strategy form component for %s', (step, expected) => {
    configure(buildStore(step));
    const fixture = TestBed.createComponent(ConnectModalComponent);
    expect(fixture.componentInstance.formComponent()).toBe(expected);
    expect(fixture.componentInstance.formInjector()).not.toBeNull();
  });

  it.each(['type-picker', 'provider-picker'] as const)(
    'returns null formComponent for %s',
    step => {
      configure(buildStore(step));
      const fixture = TestBed.createComponent(ConnectModalComponent);
      expect(fixture.componentInstance.formComponent()).toBeNull();
      expect(fixture.componentInstance.formInjector()).toBeNull();
    }
  );
});
