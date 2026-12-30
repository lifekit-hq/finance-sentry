import {type AccountBalanceItem, type CardGroup} from '../../../shared/models/wealth/wealth.model';
import {type SyncStreakAccount} from '../models/sync-streak/sync-streak.model';
import {SyncStreakUtils} from './sync-streak.utils';

function streak(id: string, currentDays: number, extra: Partial<SyncStreakAccount> = {}) {
  return {
    provider: 'enable_banking',
    kind: 'BankAccount',
    id,
    currentDays,
    longestDays: currentDays,
    lastResetReason: null,
    lastResetOn: null,
    trackedSince: '2026-09-01',
    awaitingReconsent: false,
    meetsTarget: currentDays >= 14,
    ...extra,
  } satisfies SyncStreakAccount;
}

function account(accountId: string): AccountBalanceItem {
  return {
    accountId,
    bankName: 'Monobank',
    accountType: 'Current',
    accountNumberLast4: '4821',
    currency: 'UAH',
    provider: 'monobank',
    category: 'banking',
    currentBalance: 1200,
    balanceInBaseCurrency: 27.5,
    syncStatus: 'synced',
    lastSyncTimestamp: '2026-09-15T08:00:00Z',
  };
}

function card(accounts: AccountBalanceItem[]): CardGroup {
  return {
    cardType: 'black',
    displayName: 'Black card',
    totalInBaseCurrency: 27.5,
    syncStatus: 'synced',
    accounts,
  };
}

// FIS-153: an Accounts detail says how many days in a row the connection has synced with no owner
// action (VISION.md Done measure 1), read from the sync-streak counter.
describe('SyncStreakUtils', () => {
  it("counts a bank by its shortest account's run", () => {
    const bank = {provider: 'enable_banking', accounts: [account('a1'), account('a2')]};
    expect(
      SyncStreakUtils.forInstitution(bank, [streak('a1', 23), streak('a2', 9), streak('x', 1)])
    ).toEqual({days: 9, held: false});
  });

  it('reads the accounts inside card groups too', () => {
    const mono = {
      provider: 'monobank',
      accounts: [],
      cards: [card([account('c1')])],
    };
    expect(SyncStreakUtils.forInstitution(mono, [streak('c1', 5)])).toEqual({
      days: 5,
      held: false,
    });
  });

  it('counts a broker by its credential when the streak lists none of its rows', () => {
    const ibkr = {provider: 'ibkr', accounts: [account('pos-1')]};
    expect(
      SyncStreakUtils.forInstitution(ibkr, [
        streak('cred-1', 40, {provider: 'ibkr', kind: 'BrokerageCredential'}),
      ])
    ).toEqual({days: 40, held: false});
  });

  it("never counts a bank by another bank's accounts on the same provider", () => {
    const second = {provider: 'enable_banking', accounts: [account('b1')]};
    expect(SyncStreakUtils.forInstitution(second, [streak('a1', 23)])).toBeNull();
  });

  it('holds the count while a consent waits for renewal', () => {
    const bank = {provider: 'enable_banking', accounts: [account('a1')]};
    const held = SyncStreakUtils.forInstitution(bank, [
      streak('a1', 12, {awaitingReconsent: true}),
    ]);
    expect(held).toEqual({days: 12, held: true});
    expect(SyncStreakUtils.label({days: 12, held: true})).toBe('Held until you renew consent');
  });

  it('has nothing to say for an institution the streak does not list', () => {
    expect(
      SyncStreakUtils.forInstitution({provider: 'binance', accounts: []}, [streak('a1', 3)])
    ).toBeNull();
  });

  it.each([
    [1, '1 day in a row'],
    [23, '23 days in a row'],
    [0, '0 days in a row'],
  ])('words %i days', (days, label) => {
    expect(SyncStreakUtils.label({days, held: false})).toBe(label);
  });
});
